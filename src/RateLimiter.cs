using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;

namespace Poe2LootCompanion {
    public class RateLimitCooldownException : Exception {
        public int CooldownSeconds { get; private set; }
        public string Pool { get; private set; }

        public RateLimitCooldownException(string pool, int cooldownSec)
            : base(string.Format("Trade API [{0}] cooldown ({1}s)", pool, cooldownSec)) {
            Pool = pool;
            CooldownSeconds = Math.Max(1, cooldownSec);
        }
    }

    // Dynamic header-driven rate limiter inspired by Exiled-Exchange-2 (MIT License).
    // Preserves real request timestamps across header updates and fails fast (never freezes UI for 30s!).
    public class TradeRateLimiter {
        private class BucketRule {
            public int MaxHits;
            public int WindowSec;
            public Queue<DateTime> Timestamps = new Queue<DateTime>();
        }

        private readonly object _sync = new object();
        private readonly Dictionary<string, List<BucketRule>> _buckets = new Dictionary<string, List<BucketRule>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> _retryAfterUntil = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private DateTime _globalRetryAfterUntil = DateTime.MinValue;
        private readonly string _cooldownStateFile;
        private const double LatencyBufferSec = 0.6;

        public TradeRateLimiter(string cacheDir = null) {
            // Conservative initial limits until GGG sends exact X-Rate-Limit-* headers
            InitDefault("search", 4, 10);
            InitDefault("fetch", 6, 4);
            InitDefault("exchange", 3, 10);
            if (!string.IsNullOrEmpty(cacheDir)) {
                _cooldownStateFile = Path.Combine(cacheDir, "ratelimit_cooldown.txt");
                LoadPersistedCooldown();
            }
        }

        private void LoadPersistedCooldown() {
            try {
                if (string.IsNullOrEmpty(_cooldownStateFile) || !File.Exists(_cooldownStateFile)) return;
                string raw = File.ReadAllText(_cooldownStateFile).Trim();
                long ticks;
                if (long.TryParse(raw, out ticks)) {
                    var until = new DateTime(ticks, DateTimeKind.Utc);
                    if (until > DateTime.UtcNow && (until - DateTime.UtcNow).TotalSeconds <= 610) {
                        _globalRetryAfterUntil = until;
                        Logger.Warn(string.Format("RateLimiter restored active GGG IP cooldown ({0}s remaining) — avoiding penalty escalation",
                            (int)Math.Ceiling((until - DateTime.UtcNow).TotalSeconds)));
                    }
                }
            } catch { }
        }

        private void SavePersistedCooldown(DateTime untilUtc) {
            try {
                if (string.IsNullOrEmpty(_cooldownStateFile)) return;
                File.WriteAllText(_cooldownStateFile, untilUtc.Ticks.ToString());
            } catch { }
        }

        private void InitDefault(string pool, int max, int winSec) {
            _buckets[pool] = new List<BucketRule> {
                new BucketRule { MaxHits = max, WindowSec = winSec }
            };
        }

        public int GetCooldownSeconds(string pool) {
            lock (_sync) {
                DateTime now = DateTime.UtcNow;
                double waitSec = 0;
                if (_globalRetryAfterUntil > now) {
                    waitSec = (_globalRetryAfterUntil - now).TotalSeconds;
                }
                if (_retryAfterUntil.ContainsKey(pool) && _retryAfterUntil[pool] > now) {
                    double pWait = (_retryAfterUntil[pool] - now).TotalSeconds;
                    if (pWait > waitSec) waitSec = pWait;
                }
                List<BucketRule> rules;
                if (_buckets.TryGetValue(pool, out rules)) {
                    foreach (var r in rules) {
                        double effectiveWin = r.WindowSec + LatencyBufferSec;
                        while (r.Timestamps.Count > 0 && (now - r.Timestamps.Peek()).TotalSeconds >= effectiveWin) {
                            r.Timestamps.Dequeue();
                        }
                        if (r.Timestamps.Count >= r.MaxHits) {
                            double rem = effectiveWin - (now - r.Timestamps.Peek()).TotalSeconds;
                            if (rem > waitSec) waitSec = rem;
                        }
                    }
                }
                return waitSec > 0.2 ? (int)Math.Ceiling(waitSec) : 0;
            }
        }

        // Waits up to maxWaitMs. If the required wait exceeds maxWaitMs (e.g. 429 cooldown),
        // returns FALSE immediately instead of hanging the user for 10-30 seconds!
        public bool TryWaitTurn(string pool, int maxWaitMs, out int cooldownSec) {
            cooldownSec = 0;
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(0, maxWaitMs));
            while (true) {
                int sleepMs = 0;
                lock (_sync) {
                    DateTime now = DateTime.UtcNow;
                    DateTime blockedUntil = _globalRetryAfterUntil;
                    if (_retryAfterUntil.ContainsKey(pool) && _retryAfterUntil[pool] > blockedUntil) {
                        blockedUntil = _retryAfterUntil[pool];
                    }
                    if (blockedUntil > now) {
                        sleepMs = (int)Math.Ceiling((blockedUntil - now).TotalMilliseconds) + 80;
                    } else {
                        List<BucketRule> rules;
                        if (!_buckets.TryGetValue(pool, out rules)) {
                            InitDefault(pool, 3, 10);
                            rules = _buckets[pool];
                        }

                        double maxWaitNeeded = 0;
                        foreach (var r in rules) {
                            double effectiveWin = r.WindowSec + LatencyBufferSec;
                            while (r.Timestamps.Count > 0 && (now - r.Timestamps.Peek()).TotalSeconds >= effectiveWin) {
                                r.Timestamps.Dequeue();
                            }
                            if (r.Timestamps.Count >= r.MaxHits) {
                                double remainMs = (effectiveWin - (now - r.Timestamps.Peek()).TotalSeconds) * 1000.0;
                                if (remainMs > maxWaitNeeded) maxWaitNeeded = remainMs;
                            }
                        }

                        if (maxWaitNeeded <= 0) {
                            foreach (var r in rules) r.Timestamps.Enqueue(now);
                            return true;
                        }
                        sleepMs = Math.Max(40, (int)Math.Ceiling(maxWaitNeeded) + 40);
                    }
                }

                int remainingBudget = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                if (sleepMs > remainingBudget) {
                    cooldownSec = Math.Max(1, (int)Math.Ceiling(sleepMs / 1000.0));
                    Logger.Debug(string.Format("RateLimiter[{0}] fail-fast: need {1}ms > budget {2}ms (cooldown {3}s)",
                        pool, sleepMs, Math.Max(0, remainingBudget), cooldownSec));
                    return false;
                }

                Logger.Debug(string.Format("RateLimiter[{0}] brief wait {1} ms", pool, sleepMs));
                Thread.Sleep(sleepMs);
            }
        }

        public void UpdateFromHeaders(string pool, WebHeaderCollection headers) {
            if (headers == null) return;
            string rulesHdr = headers["X-Rate-Limit-Rules"];
            if (string.IsNullOrEmpty(rulesHdr)) return;

            lock (_sync) {
                List<BucketRule> existing;
                _buckets.TryGetValue(pool, out existing);
                DateTime now = DateTime.UtcNow;

                var parsedRules = new List<BucketRule>();
                string[] ruleNames = rulesHdr.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string rn in ruleNames) {
                    string name = rn.Trim();
                    string limitStr = headers["X-Rate-Limit-" + name];
                    string stateStr = headers["X-Rate-Limit-" + name + "-State"];
                    if (string.IsNullOrEmpty(limitStr) || string.IsNullOrEmpty(stateStr)) continue;

                    string[] limParts = limitStr.Split(',');
                    string[] stParts = stateStr.Split(',');
                    for (int i = 0; i < limParts.Length && i < stParts.Length; i++) {
                        string[] lp = limParts[i].Trim().Split(':');
                        string[] sp = stParts[i].Trim().Split(':');
                        if (lp.Length < 2 || sp.Length < 2) continue;

                        int maxHits, winSec, curHits;
                        if (!int.TryParse(lp[0], out maxHits) || !int.TryParse(lp[1], out winSec) || !int.TryParse(sp[0], out curHits)) continue;

                        // Check active timeout penalty (3rd field in state header)
                        int activePenalty = 0;
                        if (sp.Length >= 3) int.TryParse(sp[2], out activePenalty);
                        if (activePenalty > 0) {
                            DateTime penUntil = now.AddSeconds(activePenalty + 1);
                            if (!_retryAfterUntil.ContainsKey(pool) || penUntil > _retryAfterUntil[pool]) {
                                _retryAfterUntil[pool] = penUntil;
                            }
                        }

                        // Leave 1 slot safety margin only on large windows (>= 10); never artificially cut small 5:10 windows!
                        int safeMax = maxHits >= 10 ? maxHits - 1 : maxHits;
                        var br = new BucketRule { MaxHits = Math.Max(1, safeMax), WindowSec = winSec };

                        // Preserve REAL timestamps from previous bucket with same WindowSec so we NEVER reset timers!
                        BucketRule prev = null;
                        if (existing != null) {
                            foreach (var ex in existing) {
                                if (ex.WindowSec == winSec) { prev = ex; break; }
                            }
                        }

                        if (prev != null) {
                            double effectiveWin = winSec + LatencyBufferSec;
                            foreach (var ts in prev.Timestamps) {
                                if ((now - ts).TotalSeconds < effectiveWin) {
                                    br.Timestamps.Enqueue(ts);
                                }
                            }
                        }

                        // If server reports more hits than our local queue (e.g. right after restart),
                        // backfill missing slots spaced backward in time instead of bunching them all at NOW!
                        while (br.Timestamps.Count < curHits) {
                            int missing = curHits - br.Timestamps.Count;
                            double backSec = Math.Min(winSec * 0.65, missing * (winSec / (double)Math.Max(2, maxHits + 1)));
                            br.Timestamps.Enqueue(now.AddSeconds(-backSec));
                        }
                        while (br.Timestamps.Count > curHits && br.Timestamps.Count > 0) {
                            br.Timestamps.Dequeue();
                        }

                        parsedRules.Add(br);
                    }
                }

                if (parsedRules.Count > 0) {
                    _buckets[pool] = parsedRules;
                }
            }
        }

        public int Record429(string pool, WebHeaderCollection headers) {
            int retrySec = 15;
            string rawRetry = headers != null ? headers["Retry-After"] : null;
            string ipState = headers != null ? headers["X-Rate-Limit-Ip-State"] : null;

            // Update dynamic headers first so any server-reported active penalty is captured too
            if (headers != null) {
                UpdateFromHeaders(pool, headers);
            }

            if (!string.IsNullOrEmpty(rawRetry)) {
                int parsed;
                if (int.TryParse(rawRetry.Trim(), out parsed) && parsed > 0) {
                    // NEVER clamp GGG's real Retry-After to 60s! Firing early doubles/escalates IP penalties (120s/300s)!
                    retrySec = Math.Min(600, parsed + 2);
                }
            } else if (!string.IsNullOrEmpty(ipState)) {
                // Fallback: extract active penalty (3rd field) from X-Rate-Limit-Ip-State if Retry-After was omitted
                foreach (string seg in ipState.Split(',')) {
                    string[] parts = seg.Trim().Split(':');
                    int pen;
                    if (parts.Length >= 3 && int.TryParse(parts[2], out pen) && pen > 0) {
                        retrySec = Math.Max(retrySec, Math.Min(600, pen + 2));
                    }
                }
            }

            DateTime until = DateTime.UtcNow.AddSeconds(retrySec);
            lock (_sync) {
                // GGG rate limits share IP state across search + fetch + exchange: pause ALL pools together!
                if (until > _globalRetryAfterUntil) _globalRetryAfterUntil = until;
                _retryAfterUntil[pool] = _globalRetryAfterUntil;
                _retryAfterUntil["search"] = _globalRetryAfterUntil;
                _retryAfterUntil["fetch"] = _globalRetryAfterUntil;
                _retryAfterUntil["exchange"] = _globalRetryAfterUntil;
            }
            if (retrySec >= 15) SavePersistedCooldown(until);

            Logger.Warn(string.Format("RateLimiter[{0}] received 429 (Retry-After={1}, IpState={2}); pausing ALL pools for {3}s",
                pool, string.IsNullOrEmpty(rawRetry) ? "none" : rawRetry, string.IsNullOrEmpty(ipState) ? "none" : ipState, retrySec));
            return retrySec;
        }
    }
}
