namespace Capsule.Testing;

/// <summary>
/// An <see cref="ITimerService"/> implementation that executes timers on request instead of according to their timeout
/// or deadline. This is useful for unit testing capsules.
/// </summary>
/// <remarks>
/// To simulate timer expiration and execute their callbacks, use <see cref="ExecuteAsync"/> or
/// <see cref="ExecuteAllAsync"/>. Timers will not fire by themselves.
/// </remarks>
public class FakeTimerService : ITimerService
{
    private readonly Dictionary<TimerReference, Func<Task>> _callbacks = new();

    public IReadOnlyList<TimerReference> Timers => _callbacks.Keys.ToList();

    public TimerReference StartSingleShot(TimeSpan timeout, Func<Task> callback, string? discriminator = null)
    {
        var cancellationTokenSource = new CancellationTokenSource();

        return Register(
            new TimerReference(timeout, Task.CompletedTask, cancellationTokenSource, discriminator),
            cancellationTokenSource,
            callback,
            discriminator
        );
    }

    public TimerReference StartSingleShot(DateTimeOffset deadline, Func<Task> callback, string? discriminator = null)
    {
        var cancellationTokenSource = new CancellationTokenSource();

        return Register(
            new TimerReference(deadline, Task.CompletedTask, cancellationTokenSource, discriminator),
            cancellationTokenSource,
            callback,
            discriminator
        );
    }

    private TimerReference Register(
        TimerReference timerReference,
        CancellationTokenSource cancellationTokenSource,
        Func<Task> callback,
        string? discriminator
    )
    {
        if (discriminator != null)
        {
            foreach (var existing in _callbacks.Keys.Where(tr => tr.Discriminator == discriminator))
            {
                existing.Cancel();
            }
        }

        _callbacks.Add(timerReference, callback);

        // Remove timers when they are cancelled. The same would happen with the real timer service.
        cancellationTokenSource.Token.Register(() => _callbacks.Remove(timerReference));

        return timerReference;
    }

    public void CancelAll()
    {
        // Cancelling removes the timers from _callbacks (see Register), so iterate over a copy
        foreach (var timerReference in _callbacks.Keys.ToList())
        {
            timerReference.Cancel();
        }
    }

    public int Count => _callbacks.Count;

    /// <summary>
    /// Simulates timer expiration for the timer represented by <paramref name="timerReference"/> and invokes its
    /// callback.
    /// </summary>
    /// <remarks>
    /// With this being a fake timer service, callbacks will be invoked directly and thus thread-safety is not
    /// guaranteed.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The timer is not pending, i.e. it has already been executed or cancelled.
    /// </exception>
    public async Task ExecuteAsync(TimerReference timerReference)
    {
        if (!_callbacks.TryGetValue(timerReference, out var callback))
        {
            throw new InvalidOperationException(
                $"Timer with {timerReference} is not pending (already executed or cancelled)"
            );
        }

        // Remove the timer before invoking the callback, so that it is gone once fired even if the callback throws.
        // The same would happen with the real timer service.
        _callbacks.Remove(timerReference);

        await callback();
    }

    /// <summary>
    /// Simulates timer expiration for all pending timers and invokes their callback.
    /// </summary>
    /// <remarks>
    /// With this being a fake timer service, callbacks will be invoked directly and thus thread-safety is not
    /// guaranteed.
    /// </remarks>
    public async Task ExecuteAllAsync()
    {
        foreach (var timerReference in _callbacks.Keys.ToList())
        {
            // Timers may have been cancelled by callbacks of earlier timers (e.g. by starting a timer with the same
            // discriminator), skip those like the real timer service would
            if (!_callbacks.ContainsKey(timerReference))
            {
                continue;
            }

            await ExecuteAsync(timerReference);
        }
    }
}
