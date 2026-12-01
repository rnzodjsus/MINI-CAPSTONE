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
    public void IsValidName_AcceptsLettersAndSpaces(string name)
    {
        Assert.True(DatabaseHelper.IsValidName(name));
    }

    [Theory]
    [InlineData("Maria123")]
    [InlineData("Renzo2")]
    [InlineData("Maria!")]
    [InlineData("Maria-Cruz")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void IsValidName_RejectsDigitsSymbolsAndEmpty(string? name)
    {
        Assert.False(DatabaseHelper.IsValidName(name));
    }
}
