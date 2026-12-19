namespace Oproto.FluentDynamoDb.Context;

/// <summary>
/// Provides ambient context for DynamoDB operation metadata.
/// Uses AsyncLocal so the context flows through async calls. Setting <see cref="EncryptionContextId"/> or running an
/// operation replaces the object for the current async flow only. It never changes the object that a parent or
/// sibling flow holds.
/// Context is automatically populated by the builder terminals (GetItemAsync, ToListAsync, PutAsync, etc.)
/// and is readable by the caller after the <c>await</c> of the terminal.
/// </summary>
/// <remarks>
/// <para>
/// A terminal installs a fresh holder in the caller's async flow before it starts and fills that holder when the
/// operation completes. <see cref="Current"/> returns the last completed operation of the flow: the holder of a call
/// that is still running, or of a call that failed (also one whose mapping failed after the response arrived), is not returned.
/// </para>
/// <para>
/// <b>Do not rely on <see cref="Current"/> for parallel calls started from one flow</b> (for example
/// <c>Task.WhenAll(a.ToListAsync(), b.ToListAsync())</c>). Each call fills only its own holder, so the calls never
/// overwrite each other's data, but <see cref="Current"/> of the calling flow points at the call that started last.
/// Read the result of each call from the builder (<c>builder.Response</c>) or run each call in its own flow (<c>Task.Run</c>).
/// </para>
/// <para>
/// The generated convenience methods (for example <c>table.Users.GetAsync(id)</c>) are not <c>async</c> methods: they
/// return the task of the builder terminal, so <see cref="Current"/> is readable after their <c>await</c> as well.
/// An <c>async</c> method of your own between the caller and the terminal (<c>async Task LoadAsync() =&gt; await ...</c>)
/// keeps the holder inside its own flow, so read <see cref="Current"/> in the method that awaits the terminal.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Execute operation (context is populated automatically)
/// var items = await table.Query&lt;Transaction&gt;()
///     .Where("pk = :pk")
///     .WithValue(":pk", "USER#123")
///     .ReturnTotalConsumedCapacity()
///     .ToListAsync();
/// 
/// // Access metadata via context
/// var context = DynamoDbOperationContext.Current;
/// if (context?.ConsumedCapacity != null)
/// {
///     _logger.LogInformation(
///         "Query consumed {Capacity} RCUs",
///         context.ConsumedCapacity.CapacityUnits);
/// }
/// </code>
/// </example>
public static class DynamoDbOperationContext
{
    private static readonly AsyncLocal<OperationContextData?> _current = new();

    /// <summary>
    /// Gets the current operation context data, or null if no operation has executed.
    /// Context is automatically populated by the builder terminals and contains metadata
    /// from the most recently completed operation in the current async flow. A call that is still
    /// running, or that failed (also at the mapping, after the response arrived), does not change what this property returns.
    /// </summary>
    public static OperationContextData? Current
    {
        get
        {
            var value = _current.Value;
            return value is { IsInFlight: true } ? value.Before : value;
        }
        internal set => _current.Value = value;
    }

    /// <summary>
    /// Installs a fresh holder in the current async flow and returns it. A terminal calls this from a
    /// non-async method, so the change persists in the caller's flow (a change made inside an async method does not
    /// flow back to its caller), and passes the holder to its async body, which fills it with
    /// <see cref="OperationContextData.Complete"/>. Each call fills only its own holder.
    /// </summary>
    internal static OperationContextData BeginOperation()
    {
        var holder = OperationContextData.CreateInFlight(Current);
        _current.Value = holder;
        return holder;
    }

    /// <summary>
    /// Makes the response of the running terminal readable to the mappers and hydrators that it calls, in the flow of its
    /// async body only. The change is made inside an async method, so it never reaches the caller: the caller's holder
    /// stays in flight and <see cref="Current"/> of the caller does not change until
    /// <see cref="OperationContextData.Publish"/> completes the holder, after the last fallible step has succeeded.
    /// </summary>
    internal static OperationContextData Stage(OperationContextData result)
    {
        _current.Value = result;
        return result;
    }

    /// <summary>
    /// Clears the current operation context.
    /// This is typically not needed as context is automatically replaced on each operation.
    /// </summary>
    public static void Clear()
    {
        _current.Value = null;
    }

    /// <summary>
    /// Gets or sets the encryption context identifier for the current async flow.
    /// This is a convenience accessor that delegates to the unified context.
    /// Used for field-level encryption to associate encrypted data with a specific context (e.g., tenant ID).
    /// </summary>
    /// <example>
    /// <code>
    /// // Set encryption context before operations
    /// DynamoDbOperationContext.EncryptionContextId = "tenant-123";
    /// 
    /// // Execute operations - encrypted fields will use this context
    /// await table.Put&lt;SecureEntity&gt;()
    ///     .WithItem(entity)
    ///     .PutAsync();
    /// </code>
    /// </example>
    public static string? EncryptionContextId
    {
        get => Current?.EncryptionContextId;
        set
        {
            // Copy on write: a child flow holds a reference to the parent's object, so writing into it would
            // change the id that the parent and the sibling flows read. Assign a fresh copy to this flow only.
            var data = Current?.Copy() ?? new OperationContextData();
            data.EncryptionContextId = value;
            _current.Value = data;
        }
    }
}
