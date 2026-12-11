using AMRTechHub.Data;

namespace AMRTechHub.Tests;

public class NameValidationTests
{
    [Theory]
    [InlineData("Maria Cruz")]
    [InlineData("Renzo")]
    [InlineData("Jose Maria De Jesus")]
    [InlineData("José")]
    [InlineData("Ana Reyes")]
    [InlineData("  Ana  ")]
    [InlineData("Juan Dela Cruz")]
    public void IsValidName_AcceptsTitleCaseLettersOnly(string name)
    {
        Assert.True(DatabaseHelper.IsValidName(name));
    }

    [Theory]
    [InlineData("maria cruz")]
    [InlineData("Maria cruz")]
    [InlineData("MARIA CRUZ")]
    [InlineData("Maria  Cruz")]
    [InlineData("Maria C")]
    [InlineData("Maria123")]
    [InlineData("Maria!")]
    [InlineData("Maria-Cruz")]
    [InlineData("O'Brien")]
    [InlineData("J.R. Santos")]
    [InlineData("12345")]
    [InlineData("---")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void IsValidName_RejectsWrongCaseDigitsAndMarks(string? name)
    {
        Assert.False(DatabaseHelper.IsValidName(name));
    }
}
