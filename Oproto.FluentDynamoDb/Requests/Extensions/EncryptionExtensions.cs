using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Entities;

namespace Oproto.FluentDynamoDb.Requests.Extensions;

/// <summary>
/// Obsolete builder extension methods that were meant to set an encryption context per operation.
/// </summary>
/// <remarks>
/// <para>
/// These methods have no effect. The <c>FieldEncryptionContext.ContextId</c> that an <c>IFieldEncryptor</c>
/// receives is the ambient <see cref="DynamoDbOperationContext.EncryptionContextId"/> of the calling async flow,
/// for both encryption and decryption. Set it before the operation:
/// </para>
/// <code>
/// DynamoDbOperationContext.EncryptionContextId = "tenant-123";
/// await table.Users.Put(user).PutAsync();
/// var users = await table.Users.Query(x => x.UserId == "u1").ToListAsync();
/// </code>
/// </remarks>
public static class EncryptionExtensions
{
    // Thread-local storage for per-operation encryption context
    // This allows the context to flow through the request builder chain
    // without modifying the builder classes themselves
    private static readonly AsyncLocal<string?> _operationContext = new();

    /// <summary>
    /// Has no effect. Set <see cref="DynamoDbOperationContext.EncryptionContextId"/> before the PutItem operation instead.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being put.</typeparam>
    /// <param name="builder">The PutItemRequestBuilder instance.</param>
    /// <param name="context">The encryption context identifier (e.g., tenant ID, customer ID).</param>
    /// <returns>The builder instance for method chaining.</returns>
    [Obsolete("Has no effect. The encryptor receives the ambient DynamoDbOperationContext.EncryptionContextId as FieldEncryptionContext.ContextId. Set DynamoDbOperationContext.EncryptionContextId before the operation instead.")]
    public static PutItemRequestBuilder<TEntity> WithEncryptionContext<TEntity>(
        this PutItemRequestBuilder<TEntity> builder,
        string context)
        where TEntity : class, IDynamoDbEntity
    {
        _operationContext.Value = context;
        return builder;
    }

    /// <summary>
    /// Has no effect. Set <see cref="DynamoDbOperationContext.EncryptionContextId"/> before the GetItem operation instead.
    /// </summary>
    /// <param name="builder">The GetItemRequestBuilder instance.</param>
    /// <param name="context">The encryption context identifier (e.g., tenant ID, customer ID).</param>
    /// <returns>The builder instance for method chaining.</returns>
    [Obsolete("Has no effect. The encryptor receives the ambient DynamoDbOperationContext.EncryptionContextId as FieldEncryptionContext.ContextId. Set DynamoDbOperationContext.EncryptionContextId before the operation instead.")]
    public static GetItemRequestBuilder<TEntity> WithEncryptionContext<TEntity>(
        this GetItemRequestBuilder<TEntity> builder,
        string context)
        where TEntity : class, IReadOnlyEntity
    {
        _operationContext.Value = context;
        return builder;
    }

    /// <summary>
    /// Has no effect. Set <see cref="DynamoDbOperationContext.EncryptionContextId"/> before the Query operation instead.
    /// </summary>
    /// <param name="builder">The QueryRequestBuilder instance.</param>
    /// <param name="context">The encryption context identifier (e.g., tenant ID, customer ID).</param>
    /// <returns>The builder instance for method chaining.</returns>
    [Obsolete("Has no effect. The encryptor receives the ambient DynamoDbOperationContext.EncryptionContextId as FieldEncryptionContext.ContextId. Set DynamoDbOperationContext.EncryptionContextId before the operation instead.")]
    public static QueryRequestBuilder<TEntity> WithEncryptionContext<TEntity>(
        this QueryRequestBuilder<TEntity> builder,
        string context)
        where TEntity : class, IReadOnlyEntity
    {
        _operationContext.Value = context;
        return builder;
    }

    /// <summary>
    /// Has no effect. Set <see cref="DynamoDbOperationContext.EncryptionContextId"/> before the UpdateItem operation instead.
    /// </summary>
    /// <param name="builder">The UpdateItemRequestBuilder instance.</param>
    /// <param name="context">The encryption context identifier (e.g., tenant ID, customer ID).</param>
    /// <returns>The builder instance for method chaining.</returns>
    [Obsolete("Has no effect. The encryptor receives the ambient DynamoDbOperationContext.EncryptionContextId as FieldEncryptionContext.ContextId. Set DynamoDbOperationContext.EncryptionContextId before the operation instead.")]
    public static UpdateItemRequestBuilder<TEntity> WithEncryptionContext<TEntity>(
        this UpdateItemRequestBuilder<TEntity> builder,
        string context)
        where TEntity : class, IDynamoDbEntity
    {
        _operationContext.Value = context;
        return builder;
    }

    /// <summary>
    /// Has no effect. Set <see cref="DynamoDbOperationContext.EncryptionContextId"/> before the DeleteItem operation instead.
    /// </summary>
    /// <param name="builder">The DeleteItemRequestBuilder instance.</param>
    /// <param name="context">The encryption context identifier (e.g., tenant ID, customer ID).</param>
    /// <returns>The builder instance for method chaining.</returns>
    [Obsolete("Has no effect. The encryptor receives the ambient DynamoDbOperationContext.EncryptionContextId as FieldEncryptionContext.ContextId. Set DynamoDbOperationContext.EncryptionContextId before the operation instead.")]
    public static DeleteItemRequestBuilder<TEntity> WithEncryptionContext<TEntity>(
        this DeleteItemRequestBuilder<TEntity> builder,
        string context)
        where TEntity : class, IDynamoDbEntity
    {
        _operationContext.Value = context;
        return builder;
    }

    /// <summary>
    /// Has no effect. Set <see cref="DynamoDbOperationContext.EncryptionContextId"/> before the Scan operation instead.
    /// </summary>
    /// <param name="builder">The ScanRequestBuilder instance.</param>
    /// <param name="context">The encryption context identifier (e.g., tenant ID, customer ID).</param>
    /// <returns>The builder instance for method chaining.</returns>
    [Obsolete("Has no effect. The encryptor receives the ambient DynamoDbOperationContext.EncryptionContextId as FieldEncryptionContext.ContextId. Set DynamoDbOperationContext.EncryptionContextId before the operation instead.")]
    public static ScanRequestBuilder<TEntity> WithEncryptionContext<TEntity>(
        this ScanRequestBuilder<TEntity> builder,
        string context)
        where TEntity : class, IReadOnlyEntity
    {
        _operationContext.Value = context;
        return builder;
    }



    /// <summary>
    /// Gets the current operation-specific encryption context.
    /// This is used internally by the library to retrieve the context set via WithEncryptionContext.
    /// </summary>
    /// <returns>The operation-specific encryption context, or null if not set.</returns>
    internal static string? GetOperationContext()
    {
        return _operationContext.Value;
    }

    /// <summary>
    /// Clears the operation-specific encryption context.
    /// This is used internally by the library after an operation completes.
    /// </summary>
    internal static void ClearOperationContext()
    {
        _operationContext.Value = null;
    }
}
