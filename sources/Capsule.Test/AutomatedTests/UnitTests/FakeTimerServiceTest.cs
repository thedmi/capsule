using Capsule.Testing;
using Shouldly;

namespace Capsule.Test.AutomatedTests.UnitTests;

public class FakeTimerServiceTest
{
    [Test]
    public async Task Timers_do_not_fire_by_themselves()
    {
        var sut = new FakeTimerService();
        var flag = false;

        sut.StartSingleShot(TimeSpan.FromMilliseconds(1), async () => flag = true);
        await Task.Delay(50);

        flag.ShouldBeFalse();
    }

    [Test]
    public async Task Timers_can_be_triggered_manually()
    {
        var sut = new FakeTimerService();

        var i = 0;

        var timer1 = sut.StartSingleShot(TimeSpan.Zero, async () => i += 1);
        sut.StartSingleShot(TimeSpan.Zero, async () => i += 2);
        await Task.Delay(50);

        i.ShouldBe(0);

        await sut.ExecuteAsync(timer1);

        i.ShouldBe(1);

        await sut.ExecuteAllAsync();

        i.ShouldBe(3);
    }

    [Test]
    public async Task Deadline_timers_do_not_fire_by_themselves()
    {
        var sut = new FakeTimerService();
        var flag = false;

        sut.StartSingleShot(DateTimeOffset.UtcNow - TimeSpan.FromDays(1), async () => flag = true);
        await Task.Delay(50);

        flag.ShouldBeFalse();
    }

    [Test]
    public async Task Deadline_timers_can_be_triggered_manually_and_expose_their_deadline()
    {
        var sut = new FakeTimerService();
        var deadline = new DateTimeOffset(2026, 8, 13, 12, 0, 0, TimeSpan.Zero);

        var i = 0;

        var timer1 = sut.StartSingleShot(deadline, async () => i += 1);
        sut.StartSingleShot(deadline, async () => i += 2);

        timer1.Deadline.ShouldBe(deadline);
        timer1.Timeout.ShouldBeNull();
        sut.Count.ShouldBe(2);

        await sut.ExecuteAsync(timer1);

        i.ShouldBe(1);

        await sut.ExecuteAllAsync();

        i.ShouldBe(3);
        sut.Count.ShouldBe(0);
    }

    [Test]
    public async Task Deadline_timers_are_cancelled_when_the_discriminator_matches()
    {
        var sut = new FakeTimerService();
        var deadline = new DateTimeOffset(2026, 8, 13, 12, 0, 0, TimeSpan.Zero);

        var i = 0;

        sut.StartSingleShot(TimeSpan.FromSeconds(10), async () => i += 1, "d1");
        var timer2 = sut.StartSingleShot(deadline, async () => i += 2, "d1");

        sut.Timers.ShouldBe([timer2]);

        await sut.ExecuteAllAsync();

        i.ShouldBe(2);
    }

    [Test]
    public async Task Execute_all_skips_timers_cancelled_by_an_earlier_callback_through_the_discriminator()
    {
        var sut = new FakeTimerService();

        var i = 0;
        TimerReference? restartedTimer = null;

        // The restarting timer is registered first, so that it is executed before the timer it cancels
        sut.StartSingleShot(
            TimeSpan.FromSeconds(1),
            async () => restartedTimer = sut.StartSingleShot(TimeSpan.FromSeconds(10), async () => i += 2, "retry")
        );
        sut.StartSingleShot(TimeSpan.FromSeconds(10), async () => i += 1, "retry");

        await sut.ExecuteAllAsync();

        i.ShouldBe(0);
        restartedTimer.ShouldNotBeNull();
        sut.Timers.ShouldBe([restartedTimer]);

        await sut.ExecuteAllAsync();

        i.ShouldBe(2);
        sut.Count.ShouldBe(0);
    }

    [Test]
    public async Task Execute_all_skips_timers_cancelled_explicitly_by_an_earlier_callback()
    {
        var sut = new FakeTimerService();
        var deadline = new DateTimeOffset(2026, 8, 13, 12, 0, 0, TimeSpan.Zero);

        var i = 0;
        TimerReference? cancelledTimer = null;

        // ReSharper disable once AccessToModifiedClosure
        sut.StartSingleShot(TimeSpan.FromSeconds(1), async () => cancelledTimer!.Cancel());
        cancelledTimer = sut.StartSingleShot(deadline, async () => i += 1);

        await sut.ExecuteAllAsync();

        i.ShouldBe(0);
        sut.Count.ShouldBe(0);
    }

    [Test]
    public async Task Timers_with_throwing_callbacks_are_no_longer_pending_after_execution()
    {
        var sut = new FakeTimerService();

        var timer = sut.StartSingleShot(
            TimeSpan.FromSeconds(1),
            () => throw new InvalidOperationException("callback failed")
        );

        var exception = await Should.ThrowAsync<InvalidOperationException>(() => sut.ExecuteAsync(timer));

        exception.Message.ShouldBe("callback failed");
        sut.Count.ShouldBe(0);
    }

    [Test]
    public async Task Executing_a_timer_that_is_not_pending_throws()
    {
        var sut = new FakeTimerService();

        var executedTimer = sut.StartSingleShot(TimeSpan.FromSeconds(1), async () => { });
        var cancelledTimer = sut.StartSingleShot(TimeSpan.FromSeconds(1), async () => { });

        await sut.ExecuteAsync(executedTimer);
        cancelledTimer.Cancel();

        await Should.ThrowAsync<InvalidOperationException>(() => sut.ExecuteAsync(executedTimer));
        await Should.ThrowAsync<InvalidOperationException>(() => sut.ExecuteAsync(cancelledTimer));
    }

    [Test]
    public async Task Cancel_all_cancels_and_removes_all_timers()
    {
        var sut = new FakeTimerService();
        var deadline = new DateTimeOffset(2026, 8, 13, 12, 0, 0, TimeSpan.Zero);

        var i = 0;

        var timer1 = sut.StartSingleShot(TimeSpan.FromSeconds(1), async () => i += 1);
        var timer2 = sut.StartSingleShot(deadline, async () => i += 2, "d1");

        sut.CancelAll();

        sut.Count.ShouldBe(0);
        timer1.CancellationToken.IsCancellationRequested.ShouldBeTrue();
        timer2.CancellationToken.IsCancellationRequested.ShouldBeTrue();

        await sut.ExecuteAllAsync();

        i.ShouldBe(0);
    }
}
