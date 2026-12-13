using System.ComponentModel;
using Oproto.FluentDynamoDb.Mapping;

namespace Oproto.FluentDynamoDb.Utility;

/// <summary>
/// The run-time check of <c>DateTimeEnforcement.Strict</c>: the <c>Kind</c> of a <see cref="DateTime"/> that is written must be
/// the <see cref="DateTimeKind"/> that its property declares (GitHub issue #330). The code that the source generator emits for
/// a <c>Strict</c> property calls these methods. The generated code lives in the application's assembly, so the class is public,
/// and it is hidden from IntelliSense because application code does not call it.
/// </summary>
/// <remarks>
/// <para>Every method returns the value it was given when its <c>Kind</c> matches, so the generated code wraps the value
/// expression and the conversion that follows is the one the property writes in every other mode. A mismatch throws before any
/// request exists. The message names the entity, the property, the declared kind and the actual kind and says how to convert.
/// It never contains the value, because the property can be <c>[Sensitive]</c> or <c>[Encrypted]</c>.</para>
/// <para>The check compares the label (<see cref="DateTime.Kind"/>), not the truth:
/// <c>DateTime.SpecifyKind(local, DateTimeKind.Utc)</c> passes and stores a wrong instant. The methods use no reflection, so the
/// class is safe for Native AOT and trimming.</para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class DateTimeKindGuard
{
    /// <summary>
    /// Checks the value of a mapped property against its declared kind.
    /// </summary>
    /// <param name="value">The value that is about to be written. A <c>DateTime?</c> is unwrapped by the caller: a null is never checked.</param>
    /// <param name="declared">The <see cref="DateTimeKind"/> that the property declares.</param>
    /// <param name="entityType">The entity type that holds the property.</param>
    /// <param name="propertyName">The name of the property.</param>
    /// <returns>The value that was passed in.</returns>
    /// <exception cref="DynamoDbMappingException">The <c>Kind</c> of the value is not the declared kind.</exception>
    public static DateTime Require(DateTime value, DateTimeKind declared, Type entityType, string propertyName)
    {
        if (value.Kind != declared)
        {
            throw DynamoDbMappingException.DateTimeKindMismatch(entityType, propertyName, declared, value.Kind);
        }
        return value;
    }

    /// <summary>
    /// Checks a <see cref="DateTime"/> argument of a generated method (a typed key parameter) against the declared kind.
    /// </summary>
    /// <param name="value">The argument.</param>
    /// <param name="declared">The <see cref="DateTimeKind"/> that the property declares.</param>
    /// <param name="parameterName">The name of the parameter, for <see cref="ArgumentException.ParamName"/>.</param>
    /// <returns>The value that was passed in.</returns>
    /// <exception cref="ArgumentException">The <c>Kind</c> of the value is not the declared kind.</exception>
    public static DateTime RequireArgument(DateTime value, DateTimeKind declared, string parameterName)
    {
        if (value.Kind != declared)
        {
            throw new ArgumentException(
                $"The {parameterName} argument is declared DateTimeKind.{declared} but the value has Kind {value.Kind}. {ConvertHint(declared)}",
                parameterName);
        }
        return value;
    }

    /// <summary>
    /// Checks the value of a <c>[TimeToLive]</c> <see cref="DateTime"/> property. A time-to-live value is an instant, so
    /// <see cref="DateTimeKind.Utc"/> and <see cref="DateTimeKind.Local"/> pass (both convert exactly) and
    /// <see cref="DateTimeKind.Unspecified"/> is rejected, because the conversion would guess that it is local time.
    /// </summary>
    /// <param name="value">The value that is about to be written. A <c>DateTime?</c> is unwrapped by the caller.</param>
    /// <param name="entityType">The entity type that holds the property.</param>
    /// <param name="propertyName">The name of the property.</param>
    /// <returns>The value that was passed in.</returns>
    /// <exception cref="DynamoDbMappingException">The value has <see cref="DateTimeKind.Unspecified"/>.</exception>
    public static DateTime RequireInstant(DateTime value, Type entityType, string propertyName)
    {
        if (value.Kind == DateTimeKind.Unspecified)
        {
            throw DynamoDbMappingException.TimeToLiveKindUnspecified(entityType, propertyName);
        }
        return value;
    }

    /// <summary>
    /// Checks one element of a list property against the declared kind. The message names the position of the element.
    /// </summary>
    /// <param name="value">The element.</param>
    /// <param name="declared">The <see cref="DateTimeKind"/> that the property declares.</param>
    /// <param name="entityType">The entity type that holds the property.</param>
    /// <param name="propertyName">The name of the property.</param>
    /// <param name="index">The zero-based position of the element.</param>
    /// <returns>The value that was passed in.</returns>
    /// <exception cref="DynamoDbMappingException">The <c>Kind</c> of the element is not the declared kind.</exception>
    public static DateTime RequireElement(DateTime value, DateTimeKind declared, Type entityType, string propertyName, int index)
    {
        if (value.Kind != declared)
        {
            throw DynamoDbMappingException.DateTimeKindMismatch(
                entityType, propertyName, declared, value.Kind, $"element {index}");
        }
        return value;
    }

    /// <summary>
    /// Checks one value of a <c>Dictionary&lt;string, DateTime&gt;</c> property against the declared kind. The message names the
    /// key of the value, unless <paramref name="includeKey"/> is false (a <c>[Sensitive]</c> property: a map key can be personal
    /// data), and then it says that it is a value.
    /// </summary>
    /// <param name="value">The map value.</param>
    /// <param name="declared">The <see cref="DateTimeKind"/> that the property declares.</param>
    /// <param name="entityType">The entity type that holds the property.</param>
    /// <param name="propertyName">The name of the property.</param>
    /// <param name="key">The key of the value.</param>
    /// <param name="includeKey">Whether the message may name <paramref name="key"/>.</param>
    /// <returns>The value that was passed in.</returns>
    /// <exception cref="DynamoDbMappingException">The <c>Kind</c> of the value is not the declared kind.</exception>
    public static DateTime RequireMapValue(
        DateTime value, DateTimeKind declared, Type entityType, string propertyName, string key, bool includeKey)
    {
        if (value.Kind != declared)
        {
            throw DynamoDbMappingException.DateTimeKindMismatch(
                entityType, propertyName, declared, value.Kind, includeKey ? $"the value for key '{key}'" : "a value");
        }
        return value;
    }

    /// <summary>
    /// How to bring a value to the declared kind. It is shared by every message of the guard, and it never mentions the value.
    /// </summary>
    /// <param name="declared">The declared kind.</param>
    internal static string ConvertHint(DateTimeKind declared) => declared switch
    {
        DateTimeKind.Utc =>
            "Convert it first, with value.ToUniversalTime(), or with DateTime.SpecifyKind(value, DateTimeKind.Utc) only if it already holds a UTC clock time.",
        DateTimeKind.Local =>
            "Convert it first, with value.ToLocalTime(), or with DateTime.SpecifyKind(value, DateTimeKind.Local) only if it already holds a local clock time.",
        _ =>
            "Create it with DateTime.SpecifyKind(value, DateTimeKind.Unspecified) if it is a wall clock time with no zone."
    };
}
