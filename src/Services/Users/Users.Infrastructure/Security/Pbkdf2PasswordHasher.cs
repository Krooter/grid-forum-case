using System.Security.Cryptography;
using Users.Application;
using Users.Domain;

namespace Users.Infrastructure.Security;

/// <summary>Passwords as PBKDF2-SHA256 with a random salt per account (spec/features/01-accounts.md §1).</summary>
public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const int SaltBytes = 16;
    private const int HashBytes = 32;
    // OWASP's figure for PBKDF2-HMAC-SHA256. Stored with each hash, so raising it leaves old accounts valid.
    private const int Iterations = 600_000;

    // What sign-in checks a password against when the username is unknown, so that an unknown
    // user costs the same time as a wrong password.
    private static readonly StoredPassword Decoy = Derive(Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));

    public StoredPassword Hash(string password) => Derive(password);

    /// <summary>Compares in constant time. With no stored password it still does the work and answers <c>false</c>.</summary>
    public bool Verify(string password, StoredPassword? stored)
    {
        var expected = stored ?? Decoy;
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, expected.Salt, expected.Iterations, HashAlgorithmName.SHA256, expected.Hash.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected.Hash) && stored is not null;
    }

    private static StoredPassword Derive(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        return new StoredPassword(Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashBytes), salt, Iterations);
    }
}
