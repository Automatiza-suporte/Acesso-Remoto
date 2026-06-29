using RemoteAccess.Host.Session;

namespace RemoteAccess.Host.Tests.Session;

public class SessionPasswordTests
{
    [Fact]
    public void Generate_Returns_Requested_Length_Of_Digits()
    {
        string pwd = SessionPassword.Generate(6);
        Assert.Equal(6, pwd.Length);
        Assert.All(pwd, c => Assert.InRange(c, '0', '9'));
    }

    [Fact]
    public void Generate_Produces_Different_Values()
    {
        var values = new HashSet<string>();
        for (int i = 0; i < 50; i++)
            values.Add(SessionPassword.Generate(6));
        // Astronomically unlikely to collide into a tiny set if RNG works.
        Assert.True(values.Count > 40);
    }

    [Fact]
    public void Generate_Rejects_NonPositive_Length()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SessionPassword.Generate(0));
    }
}
