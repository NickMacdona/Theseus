using Theseus.ViewModels.Primitives;

namespace Theseus.ViewModels.Tests.Primitives;

public sealed class AsyncCommandTests
{
    [Test]
    public async Task WhileItRuns_ItCannotRunAgain_AndCanOnceItHasFinished()
    {
        TaskCompletionSource finish = new();
        int runs = 0;
        AsyncCommand command = new(_ => { runs++; return finish.Task; }, _ => { });

        Task first = command.ExecuteAsync(null);
        bool canWhileRunning = command.CanExecute(null);
        await command.ExecuteAsync(null);
        finish.SetResult();
        await first;

        Assert.Multiple(() =>
        {
            Assert.That(canWhileRunning, Is.False);
            Assert.That(runs, Is.EqualTo(1));
            Assert.That(command.CanExecute(null), Is.True);
        });
    }

    [Test]
    public async Task AFailure_GoesToTheErrorReport_AndIsNotThrown()
    {
        List<Exception> reported = [];
        AsyncCommand command = new(_ => throw new InvalidOperationException("git is not installed"), reported.Add);

        await command.ExecuteAsync(null);

        Assert.Multiple(() =>
        {
            Assert.That(reported.Select(failure => failure.Message), Is.EqualTo(new[] { "git is not installed" }));
            Assert.That(command.IsRunning, Is.False);
        });
    }

    [Test]
    public async Task StartingAndFinishing_EachSayTheAnswerMayHaveChanged()
    {
        AsyncCommand command = new(_ => Task.CompletedTask, _ => { });
        int raised = 0;
        command.CanExecuteChanged += (_, _) => raised++;

        await command.ExecuteAsync(null);

        Assert.That(raised, Is.EqualTo(2));
    }

    [Test]
    public async Task WhenItsConditionSaysNo_TheWorkDoesNotRun()
    {
        int runs = 0;
        AsyncCommand command = new(_ => { runs++; return Task.CompletedTask; }, _ => { }, _ => false);

        await command.ExecuteAsync(null);

        Assert.That(runs, Is.Zero);
    }
}
