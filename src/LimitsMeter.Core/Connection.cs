namespace LimitsMeter.Core;

public enum ConnectStep { Checking, Missing, Installing, InstallFailed, SignIn, SigningIn, Ready, Old, Error }

/// <summary>Leads from nothing to the first numbers of one service: install its program, sign in, check.</summary>
public sealed class Connection(Service service, Func<Task<Reading>> read, Func<CancellationToken, Task<bool>> install, Func<CancellationToken, Task> signIn)
{
    private CancellationTokenSource? work;

    public Service Service { get; } = service;
    public ConnectStep Step { get; private set; } = ConnectStep.Checking;
    public Reading Reading { get; private set; } = new();
    public bool Busy => Step is ConnectStep.Checking or ConnectStep.Installing or ConnectStep.SigningIn;
    public event Action? Changed;

    public async Task Check()
    {
        if (work != null) return; // An installation or a sign-in checks by itself at its end.
        Go(ConnectStep.Checking);
        Reading = await read();
        if (work != null) return;
        Go(Reading.State switch
        {
            ReadingState.Ok => ConnectStep.Ready,
            ReadingState.Missing => ConnectStep.Missing,
            ReadingState.SignIn => ConnectStep.SignIn,
            ReadingState.Old => ConnectStep.Old,
            _ => ConnectStep.Error,
        });
    }

    public Task Install() => Do(ConnectStep.Installing, install);

    public Task SignIn() => Do(ConnectStep.SigningIn, async stop => { await signIn(stop); return true; });

    public void Cancel() => work?.Cancel();

    private async Task Do(ConnectStep step, Func<CancellationToken, Task<bool>> action)
    {
        if (work != null) return;
        work = new CancellationTokenSource();
        Go(step);
        var done = true;
        try { done = await action(work.Token); }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { done = false; }
        work.Dispose();
        work = null;
        if (done) await Check();
        else Go(ConnectStep.InstallFailed);
    }

    private void Go(ConnectStep step)
    {
        Step = step;
        Changed?.Invoke();
    }
}
