using VyshBuild.Shared;
using Xunit;

namespace VyshBuild.Tests;

public sealed class InputRulesTests
{
    [Theory]
    [InlineData("HW/3")]
    [InlineData("HW\\3")]
    [InlineData("HW%2F3")]
    [InlineData("..")]
    public void AssignmentCannotBreakUrlPath(string name)
    {
        void Act()
        {
            InputRules.Assignment(name);
        }
        Assert.Equal(400, Assert.Throws<ServiceException>(Act).StatusCode);
    }

    [Fact]
    public void AssignmentAllowsRussianLettersSpacesAndNumbers()
    {
        Assert.Equal("КПО ДЗ-3.1", InputRules.Assignment("  КПО ДЗ-3.1  "));
    }
}
