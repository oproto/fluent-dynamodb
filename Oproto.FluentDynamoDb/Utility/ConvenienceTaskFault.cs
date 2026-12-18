using System.ComponentModel;
using System.Runtime.ExceptionServices;

namespace Oproto.FluentDynamoDb.Utility;

/// <summary>
/// Turns an exception that a convenience method catches while it configures a builder into the task that the method returns
/// (GitHub issue #421). The convenience methods (<c>table.Users.GetAsync(id)</c>, <c>UpdateAsync(id, configure)</c> and the
/// others) are not <c>async</c>, so that the terminal installs the operation context in the caller's flow. They still report a
/// failure through the returned task, as an <c>async</c> method does, and the code that the source generator emits calls this
/// class. The generated code lives in the application's assembly, so the class is public, and it is hidden from IntelliSense
/// because application code does not call it.
/// </summary>
/// <remarks>
/// An <c>async</c> method that throws <see cref="OperationCanceledException"/> returns a canceled task, and any other exception
/// gives a faulted task. <see cref="Task.FromException(Exception)"/> would make the first case faulted, so the exception is
/// thrown inside an <c>async</c> method here and the task gets the state that the original method gave it. The methods use no
/// reflection, so the class is safe for Native AOT and trimming.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class ConvenienceTaskFault
{
    /// <summary>
    /// Returns a completed task that carries the exception: canceled for an <see cref="OperationCanceledException"/>, faulted otherwise.
    /// </summary>
    /// <param name="fault">The exception that the convenience method caught.</param>
    /// <returns>A canceled or faulted task. Awaiting it throws <paramref name="fault"/>.</returns>
    public static Task From(Exception fault)
    {
        if (fault is OperationCanceledException)
        {
            return Rethrow(fault);
        }

        return Task.FromException(fault);
    }

    /// <summary>
    /// Returns a completed task of <typeparamref name="T"/> that carries the exception: canceled for an
    /// <see cref="OperationCanceledException"/>, faulted otherwise.
    /// </summary>
    /// <typeparam name="T">The result type of the convenience method.</typeparam>
    /// <param name="fault">The exception that the convenience method caught.</param>
    /// <returns>A canceled or faulted task. Awaiting it throws <paramref name="fault"/>.</returns>
    public static Task<T> From<T>(Exception fault)
    {
        if (fault is OperationCanceledException)
        {
            return Rethrow<T>(fault);
        }

        return Task.FromException<T>(fault);
    }

#pragma warning disable CS1998 // The exception is thrown on purpose: the async state machine decides canceled or faulted.
    private static async Task Rethrow(Exception fault)
    {
        ExceptionDispatchInfo.Capture(fault).Throw();
    }

    private static async Task<T> Rethrow<T>(Exception fault)
    {
        ExceptionDispatchInfo.Capture(fault).Throw();
        return default!;
    }
#pragma warning restore CS1998
}
