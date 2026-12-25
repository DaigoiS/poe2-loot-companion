using System;

namespace Poe2LootCompanion {
    public static class UiText {
        public static bool IsRu { get; set; }

        public static void SetLanguage(string gameLanguage) {
            IsRu = string.Equals(gameLanguage, "ru", StringComparison.OrdinalIgnoreCase);
        }

        public static string T(string en, string ru) {
            return IsRu ? ru : en;
        }
    }
}
