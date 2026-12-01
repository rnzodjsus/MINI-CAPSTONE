using AMRTechHub.Security;

namespace AMRTechHub.Tests;

public class PasswordHashingTests
{
    private const string Password = "CorrectHorse!42";

    [Fact]
    public void Hash_ProducesStrongFormat_Within256Chars()
    {
        string hash = PasswordHashing.Hash(Password);

        Assert.False(string.IsNullOrWhiteSpace(hash));
        Assert.False(PasswordHashing.IsLegacySha256(hash));
        Assert.True(hash.Length <= 256);
    }

    [Fact]
    public void Verify_CorrectPassword_SucceedsWithoutRehash()
    {
        string hash = PasswordHashing.Hash(Password);

        Assert.True(PasswordHashing.Verify(hash, Password, out bool needsRehash));
        Assert.False(needsRehash);
    }

    [Fact]
    public void Hash_IsSalted_DifferentHashesForSamePassword()
    {
        string first = PasswordHashing.Hash(Password);
        string second = PasswordHashing.Hash(Password);

        Assert.NotEqual(first, second);
        Assert.True(PasswordHashing.Verify(first, Password, out _));
        Assert.True(PasswordHashing.Verify(second, Password, out _));
    }

    [Fact]
    public void Verify_WrongPassword_Fails()
    {
        string hash = PasswordHashing.Hash(Password);

        Assert.False(PasswordHashing.Verify(hash, "WrongPassword!", out _));
    }

    [Fact]
    public void Verify_LegacyHash_SucceedsAndFlagsRehash()
    {
        string legacy = PasswordHashing.ComputeLegacySha256(Password);

        Assert.True(PasswordHashing.Verify(legacy, Password, out bool needsRehash));
        Assert.True(needsRehash);
    }

    [Fact]
    public void Verify_LegacyHash_WrongPassword_Fails()
    {
        string legacy = PasswordHashing.ComputeLegacySha256(Password);

        Assert.False(PasswordHashing.Verify(legacy, "not-it", out _));
    }

    [Fact]
    public void Verify_LegacyHash_Uppercase_IsAccepted()
    {
        string legacy = PasswordHashing.ComputeLegacySha256(Password).ToUpperInvariant();

        Assert.True(PasswordHashing.Verify(legacy, Password, out bool needsRehash));
        Assert.True(needsRehash);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-hash")]
    [InlineData("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    public void Verify_GarbageStoredHash_Fails(string storedHash)
    {
        Assert.False(PasswordHashing.Verify(storedHash, Password, out _));
    }

    [Fact]
    public void Verify_NullOrEmptyInputs_Fail()
    {
        Assert.False(PasswordHashing.Verify(null, Password, out _));
        Assert.False(PasswordHashing.Verify(PasswordHashing.Hash(Password), null, out _));
        Assert.False(PasswordHashing.Verify("", "", out _));
    }

    [Fact]
    public void ComputeLegacySha256_MatchesKnownVector()
    {
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            PasswordHashing.ComputeLegacySha256("abc"));
    }
}
