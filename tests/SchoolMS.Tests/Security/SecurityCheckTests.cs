using SchoolMS.Infrastructure.Security;

namespace SchoolMS.Tests.Security;

public class SecurityCheckTests
{
    [Theory]
    [InlineData("localhost", true)]
    [InlineData("localhost, ::1", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("", true)]
    [InlineData("*", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("localhost,192.168.1.10", false)]
    public void Detects_a_database_listening_on_the_network(string listen, bool localOnly) =>
        SecurityCheck.IsLocalOnly(listen).Should().Be(localOnly);

    [Theory]
    [InlineData("Host=localhost;Database=schoolms;Username=postgres;Password=postgres", true)]
    [InlineData("Host=localhost;Database=schoolms;Username=schoolms;Password=schoolms", true)]
    [InlineData("Host=localhost;Database=schoolms;Username=schoolms;Password=Xk29-fq8LmPz", false)]
    public void Detects_the_development_password(string cs, bool weak) =>
        SecurityCheck.UsesDevelopmentPassword(cs).Should().Be(weak);

    [Theory]
    [InlineData("Host=localhost;Database=x", false)]
    [InlineData("Host=127.0.0.1;Database=x", false)]
    [InlineData("Host=/var/run/postgresql;Database=x", false)]
    [InlineData("Host=192.168.1.5;Database=x", true)]
    public void Detects_a_remote_database(string cs, bool remote) =>
        SecurityCheck.IsRemoteHost(cs).Should().Be(remote);
}
