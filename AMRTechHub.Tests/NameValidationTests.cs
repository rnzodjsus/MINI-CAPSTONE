using AMRTechHub.Data;

namespace AMRTechHub.Tests;

public class NameValidationTests
{
    [Theory]
    [InlineData("Maria Cruz")]
    [InlineData("Renzo")]
    [InlineData("Jose Maria De Jesus")]
    [InlineData("José")]
    [InlineData("  Ana  ")]
    [InlineData("Maria123")]
    [InlineData("Renzo2")]
    [InlineData("Maria-Cruz")]
    [InlineData("O'Brien")]
    [InlineData("J.R. Santos")]
    public void IsValidName_AcceptsAlphanumericAndCommonMarks(string name)
    {
        Assert.True(DatabaseHelper.IsValidName(name));
    }

    [Theory]
    [InlineData("Maria!")]
    [InlineData("12345")]
    [InlineData("---")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void IsValidName_RejectsSymbolsDigitsOnlyAndEmpty(string? name)
    {
        Assert.False(DatabaseHelper.IsValidName(name));
    }
}
