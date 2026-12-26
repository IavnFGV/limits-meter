using System.Windows;
using AppSupport;

namespace LimitsMeter.App;

/// <summary>After a failure of the widget, or when the running one does not answer: says so and gives the two ways out, a new version and a message to the developer.</summary>
internal static class RescueWindow
{
    public static int Run(Updates updates, Feedback feedback, RunLog log, string lockName, bool hung = false)
    {
        using var only = new EventWaitHandle(false, EventResetMode.AutoReset, lockName + ".Rescue", out var first);
        if (!first) return 0; // The question is already on the screen.
        // The installer asks exactly this process to leave.
        using var leave = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\LimitsMeter.Exit.{Environment.ProcessId}");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        App.Dress(app);
        ThreadPool.RegisterWaitForSingleObject(leave, (_, _) => app.Dispatcher.BeginInvoke(() => { log.Leave("installer"); app.Shutdown(); }), null, -1, executeOnlyOnce: true);
        app.SessionEnding += (_, _) => log.Leave("windows");
        app.Startup += (_, _) =>
        {
            log.Ready();
            var answer = MessageBox.Show((hung ? "Виджет уже запущен, но не отвечает. Чтобы запустить его заново, завершите LimitsMeter в диспетчере задач.\n\n"
                    : "Виджет закрылся из-за ошибки. Причина записана в журнал на этом компьютере.\n\n") + "Открыть окно, где можно поставить новую версию или написать разработчику? Запись о сбое войдёт в сообщение, перед отправкой её видно.",
                "Limits Meter", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.Yes);
            if (answer != MessageBoxResult.Yes) { app.Shutdown(); return; }
            var window = new SettingsWindow(updates, feedback, () => { log.Leave("update"); app.Shutdown(); });
            window.Closed += (_, _) => app.Shutdown();
            window.Open(Section.Update); // Perhaps it is already repaired there.
        };
        return app.Run();
    }
}
