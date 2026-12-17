using LimitsMeter.Core;

namespace LimitsMeter.Tests;

public class ConnectionTests
{
    private ReadingState state = ReadingState.Missing;
    private readonly List<ConnectStep> steps = [];

    private Connection Create(Func<CancellationToken, Task<bool>> install)
    {
        var connection = new Connection(Service.Claude, () => Task.FromResult(new Reading(50, null, 40, null, State: state)), install,
            _ => { state = ReadingState.Ok; return Task.CompletedTask; });
        connection.Changed += () => steps.Add(connection.Step);
        return connection;
    }

    [Fact]
    public async Task It_leads_from_nothing_to_the_numbers()
    {
        var connection = Create(_ => { state = ReadingState.SignIn; return Task.FromResult(true); });
        await connection.Check();
        await connection.Install();
        await connection.SignIn();
        Assert.Equal([ConnectStep.Checking, ConnectStep.Missing, ConnectStep.Installing, ConnectStep.Checking, ConnectStep.SignIn,
            ConnectStep.SigningIn, ConnectStep.Checking, ConnectStep.Ready], steps);
        Assert.Equal(50, connection.Reading.Weekly);
    }

    /// <summary>Really installs the programs, so only on the disposable computer of GitHub.</summary>
    [Theory]
    [InlineData(Service.Claude)]
    [InlineData(Service.Codex)]
    public async Task The_official_installers_work_on_a_fresh_computer(Service service)
    {
        if (Environment.GetEnvironmentVariable("LIVE_INSTALL") != "1") return;
        Assert.Null(Cli.Find(service));
        Assert.True(await Cli.Install(service, CancellationToken.None));
        var data = Directory.CreateTempSubdirectory().FullName;
        Assert.Equal(ReadingState.SignIn, (await new Usage(data).Read(service)).State);
    }

    [Fact]
    public async Task A_failure_is_told_and_a_cancelled_installation_is_not_one()
    {
        var connection = Create(_ => throw new IOException());
        await connection.Install();
        Assert.Equal(ConnectStep.InstallFailed, connection.Step);

        connection = Create(async stop => { await Task.Delay(-1, stop); return true; });
        var work = connection.Install();
        await connection.Install(); // The second click changes nothing.
        await connection.Check();
        Assert.Equal(ConnectStep.Installing, connection.Step);
        connection.Cancel();
        await work;
        Assert.Equal(ConnectStep.Missing, connection.Step);
    }
}
