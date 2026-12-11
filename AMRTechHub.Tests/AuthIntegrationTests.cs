using AMRTechHub.Models;
using AMRTechHub.Security;

namespace AMRTechHub.Tests;

public class AuthIntegrationTests : IClassFixture<TestDatabaseFixture>
{
    private const string Password = "TestPass123!";
    private readonly TestDatabaseFixture _fixture;

    public AuthIntegrationTests(TestDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    private static string UniqueEmail() => $"captest.{Guid.NewGuid():N}@example.com";

    private UserAccount RegisterCustomer(string email, string password = Password)
    {
        var result = _fixture.Db.RegisterUser("Cruz", "Maria", null, email, "09171234567", null, null, password, "Customer");
        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.User);
        return result.User!;
    }

    [Fact]
    public void Register_ThenAuthenticate_Succeeds_WithStrongHashStored()
    {
        string email = UniqueEmail();
        RegisterCustomer(email);

        string? stored = TestDatabaseFixture.ReadStoredHash(email);
        Assert.NotNull(stored);
        Assert.False(PasswordHashing.IsLegacySha256(stored));

        var user = _fixture.Db.AuthenticateUser(email, Password, "Customer");
        Assert.NotNull(user);
        Assert.Equal(email, user!.Email);
    }

    [Fact]
    public void Authenticate_WrongPassword_Fails()
    {
        string email = UniqueEmail();
        RegisterCustomer(email);

        Assert.Null(_fixture.Db.AuthenticateUser(email, "WrongPass999!", "Customer"));
    }

    [Fact]
    public void Authenticate_WrongRole_Fails()
    {
        string email = UniqueEmail();
        RegisterCustomer(email);

        Assert.Null(_fixture.Db.AuthenticateUser(email, Password, "Staff"));
    }

    [Fact]
    public void LegacyHash_IsUpgraded_OnSuccessfulLogin()
    {
        string email = UniqueEmail();
        RegisterCustomer(email);

        TestDatabaseFixture.WriteStoredHash(email, PasswordHashing.ComputeLegacySha256(Password));
        Assert.True(PasswordHashing.IsLegacySha256(TestDatabaseFixture.ReadStoredHash(email)!));

        var user = _fixture.Db.AuthenticateUser(email, Password, "Customer");
        Assert.NotNull(user);

        string? upgraded = TestDatabaseFixture.ReadStoredHash(email);
        Assert.NotNull(upgraded);
        Assert.False(PasswordHashing.IsLegacySha256(upgraded));
        Assert.True(PasswordHashing.Verify(upgraded, Password, out bool needsRehash));
        Assert.False(needsRehash);

        Assert.NotNull(_fixture.Db.AuthenticateUser(email, Password, "Customer"));
    }

    [Fact]
    public void LegacyHash_WrongPassword_Fails_AndHashUnchanged()
    {
        string email = UniqueEmail();
        RegisterCustomer(email);

        string legacy = PasswordHashing.ComputeLegacySha256(Password);
        TestDatabaseFixture.WriteStoredHash(email, legacy);

        Assert.Null(_fixture.Db.AuthenticateUser(email, "BadPass123!", "Customer"));

        string? after = TestDatabaseFixture.ReadStoredHash(email);
        Assert.Equal(legacy, after);
        Assert.True(PasswordHashing.IsLegacySha256(after!));
    }

    [Fact]
    public void Register_RejectsSymbolsInName()
    {
        var result = _fixture.Db.RegisterUser("Cruz!", "Maria", null, UniqueEmail(), "09171234567", null, null, Password, "Customer");

        Assert.False(result.Success);
        Assert.Contains("Name Exception", result.Message);
    }

    [Fact]
    public void Register_RejectsInvalidPhone()
    {
        var result = _fixture.Db.RegisterUser("Cruz", "Maria", null, UniqueEmail(), "12345", null, null, Password, "Customer");

        Assert.False(result.Success);
        Assert.Contains("Invalid Phone", result.Message);
    }

    [Fact]
    public void Register_RejectsDuplicateEmail()
    {
        string email = UniqueEmail();
        RegisterCustomer(email);

        var duplicate = _fixture.Db.RegisterUser("Cruz", "Maria", null, email, "09171234567", null, null, Password, "Customer");

        Assert.False(duplicate.Success);
        Assert.Contains("already exists", duplicate.Message);
    }

    [Fact]
    public void ResetPassword_StoresStrongHash_AndOldPasswordStopsWorking()
    {
        string email = UniqueEmail();
        RegisterCustomer(email);

        var reset = _fixture.Db.ResetUserPassword(email, "Customer", "NewPass456!");
        Assert.True(reset.Success, reset.Message);

        string? stored = TestDatabaseFixture.ReadStoredHash(email);
        Assert.NotNull(stored);
        Assert.False(PasswordHashing.IsLegacySha256(stored));

        Assert.Null(_fixture.Db.AuthenticateUser(email, Password, "Customer"));
        Assert.NotNull(_fixture.Db.AuthenticateUser(email, "NewPass456!", "Customer"));
    }
}
