using System;
using System.Threading;
namespace NaturplayMath.Computation;

/// <summary>Options for one operation, never attached to a mathematical value.</summary>
public sealed class ComputationContext
{
    private ComputationSession? sharedSession;
    public static ComputationContext Default { get; } = new();
    public CancellationToken CancellationToken { get; }
    public int? MaxOperations { get; }
    public IProgress<ComputationProgress>? Progress { get; }
    public TimeSpan ProgressInterval { get; }
    /// <summary>Largest exact rational or integer produced by expansion; larger exact powers stay symbolic.</summary>
    public int ExactBitLimit { get; }
    /// <summary>Largest number of terms in one expanded polynomial.</summary>
    public int TermLimit { get; }
    public ComputationContext(CancellationToken cancellationToken = default, int? maxOperations = null,
        IProgress<ComputationProgress>? progress = null, TimeSpan? progressInterval = null, int exactBitLimit = 1 << 16, int termLimit = 1024)
    {
        if (maxOperations <= 0) throw new ArgumentOutOfRangeException(nameof(maxOperations));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(exactBitLimit);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(termLimit);
        CancellationToken = cancellationToken; MaxOperations = maxOperations;
        Progress = progress;
        ProgressInterval = progressInterval ?? TimeSpan.FromMilliseconds(100);
        if (ProgressInterval < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(progressInterval));
        ExactBitLimit = exactBitLimit; TermLimit = termLimit;
    }
    /// <summary>The same policy observing another token, as used for linked asynchronous calls.</summary>
    public ComputationContext WithCancellation(CancellationToken cancellationToken)
        => new(cancellationToken, MaxOperations, Progress, ProgressInterval, ExactBitLimit, TermLimit);
    internal ComputationSession Start() { var session = sharedSession ?? new ComputationSession(this); session.Check(); return session; }
    // A bound copy stays inside a single synchronous operation; public contexts remain safely reusable.
    internal ComputationContext Bind(ComputationSession session) => new(CancellationToken, MaxOperations, Progress, ProgressInterval, ExactBitLimit, TermLimit) { sharedSession = session };
}
