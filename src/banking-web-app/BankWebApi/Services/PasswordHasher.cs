using System;
using System.Security.Cryptography;
using System.Text;

namespace BankWebApi.Services
{
    public static class PasswordHasher
    {
        public static string Hash(string password)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(password ?? ""));
            return Convert.ToHexString(bytes); // 64-char uppercase hex
        }

        public static bool IsSha256Hex(string? s)
        {
            if (string.IsNullOrEmpty(s) || s.Length != 64) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool isHex = (c >= '0' && c <= '9') ||
                             (c >= 'a' && c <= 'f') ||
                             (c >= 'A' && c <= 'F');
                if (!isHex) return false;
            }
            return true;
        }

        /// <summary>
        /// Backward-compatible verify:
        /// - If stored looks like a SHA-256 hex, hash the supplied password and compare.
        /// - Otherwise compare raw strings (for legacy/plain storage).
        /// </summary>
        public static bool VerifyFlexible(string password, string stored)
        {
            if (IsSha256Hex(stored))
                return string.Equals(Hash(password), stored, StringComparison.OrdinalIgnoreCase);

            return string.Equals(password ?? "", stored ?? "", StringComparison.Ordinal);
        }
    }
}
