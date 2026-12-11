namespace Oproto.FluentDynamoDb.Encryption.Kms;

/// <summary>What the blind index code checks about a KMS key reference: only whether it is an alias.</summary>
internal static class KmsKeyReference
{
    private const string AliasPrefix = "alias/";

    /// <summary>
    /// <c>true</c> for the two shapes of an alias: <c>alias/name</c>, and an ARN whose resource part starts with <c>alias/</c>
    /// (<c>arn:partition:kms:region:account:alias/name</c>). Every other malformed reference is left to KMS.
    /// </summary>
    internal static bool IsAlias(string reference)
    {
        if (reference.StartsWith(AliasPrefix, StringComparison.Ordinal))
        {
            return true;
        }

        if (reference.StartsWith("arn:", StringComparison.Ordinal))
        {
            // arn:partition:service:region:account-id:resource (the resource may hold ':' after the fifth)
            var parts = reference.Split(':', 6);
            return parts.Length == 6 && parts[5].StartsWith(AliasPrefix, StringComparison.Ordinal);
        }

        return false;
    }

    /// <summary>
    /// Validates a configured key reference. The exception names the key version only, never the reference.
    /// </summary>
    internal static void RequireFixedKey(string? reference, int keyVersion, string paramName)
    {
        if (reference is null)
        {
            throw new ArgumentNullException(paramName, $"The key id of key version {keyVersion} must not be null.");
        }

        if (string.IsNullOrWhiteSpace(reference))
        {
            throw new ArgumentException($"The key id of key version {keyVersion} must not be blank.", paramName);
        }

        if (IsAlias(reference))
        {
            throw new ArgumentException(
                $"The key id of key version {keyVersion} is an alias. A key id or key ARN of a fixed key is required, because an alias can be retargeted and the stored values of the key version would become unsearchable.",
                paramName);
        }
    }
}
