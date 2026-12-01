using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace AMRTechHub.Security;

// Central password hashing policy: salted PBKDF2 (ASP.NET Core PasswordHasher, V3)
// with transparent upgrade of legacy unsalted SHA-256 hashes on successful sign-in.
public static class PasswordHashing
{
    private sealed class HashSubject { }

    private static readonly HashSubject Subject = new();
    private static readonly PasswordHasher<HashSubject> Hasher = new(
        Options.Create(new PasswordHasherOptions { IterationCount = 210_000 }));

    public static string Hash(string password) => Hasher.HashPassword(Subject, password);

    public static bool Verify(string? storedHash, string? password, out bool needsRehash)
    {
        needsRehash = false;
        if (string.IsNullOrEmpty(storedHash) || string.IsNullOrEmpty(password))
            return false;

        if (IsLegacySha256(storedHash))
        {
            if (!string.Equals(ComputeLegacySha256(password), storedHash, StringComparison.OrdinalIgnoreCase))
                return false;
            needsRehash = true;
            return true;
        }

        PasswordVerificationResult result;
        try
        {
            result = Hasher.VerifyHashedPassword(Subject, storedHash, password);
        }
        catch (FormatException)
        {
            return false;
        }
        if (result == PasswordVerificationResult.Failed)
            return false;
        needsRehash = result == PasswordVerificationResult.SuccessRehashNeeded;
        return true;
    }

    public static bool IsLegacySha256(string? storedHash) =>
        storedHash is { Length: 64 } && storedHash.All(Uri.IsHexDigit);

    public static string ComputeLegacySha256(string rawData)
    {
        byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawData));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
