using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Oproto.FluentDynamoDb.SourceGenerator.Models;

namespace Oproto.FluentDynamoDb.SourceGenerator.Analysis;

/// <summary>
/// Analyzes security attributes (Sensitive and Encrypted) on properties.
/// </summary>
internal class SecurityAttributeAnalyzer
{
    private readonly List<Diagnostic> _diagnostics;

    /// <param name="diagnostics">Receives DYNDB159 for an attribute argument that cannot be read; a throwaway list when omitted.</param>
    public SecurityAttributeAnalyzer(List<Diagnostic>? diagnostics = null)
    {
        _diagnostics = diagnostics ?? new List<Diagnostic>();
    }

    /// <summary>
    /// Analyzes a property for security attributes.
    /// </summary>
    /// <param name="property">The property model to analyze.</param>
    /// <param name="semanticModel">The semantic model for symbol resolution.</param>
    /// <returns>Security information for the property.</returns>
    public SecurityInfo AnalyzeProperty(PropertyModel property, SemanticModel semanticModel)
    {
        if (property.PropertyDeclaration == null)
        {
            return new SecurityInfo();
        }

        var securityInfo = new SecurityInfo();

        // Check for SensitiveAttribute
        var sensitiveAttr = GetAttribute(property.PropertyDeclaration, semanticModel, "SensitiveAttribute");
        securityInfo.IsSensitive = sensitiveAttr != null;

        // Check for EncryptedAttribute
        var encryptedAttr = GetAttribute(property.PropertyDeclaration, semanticModel, "EncryptedAttribute");
        if (encryptedAttr != null)
        {
            securityInfo.IsEncrypted = true;
            securityInfo.EncryptionConfig = ExtractEncryptionConfig(encryptedAttr, semanticModel);
            
            // Encrypted properties are automatically treated as sensitive
            // This ensures encrypted data is redacted in logs without requiring both attributes
            securityInfo.IsSensitive = true;
        }

        return securityInfo;
    }

    private EncryptionConfig ExtractEncryptionConfig(AttributeSyntax encryptedAttr, SemanticModel semanticModel)
    {
        var config = new EncryptionConfig
        {
            CacheTtlSeconds = 300 // Default value
        };

        // Extract named arguments
        if (encryptedAttr.ArgumentList != null)
        {
            var reader = new AttributeArgumentReader(semanticModel, _diagnostics);
            foreach (var arg in encryptedAttr.ArgumentList.Arguments)
            {
                switch (arg.NameEquals?.Name.Identifier.ValueText)
                {
                    case "CacheTtlSeconds":
                        config.CacheTtlSeconds = reader.ReadInt(arg, "Encrypted") ?? config.CacheTtlSeconds;
                        break;
                    case "KeyAlias":
                        config.KeyAlias = reader.ReadString(arg, "Encrypted");
                        break;
                }
            }
        }

        return config;
    }

    private AttributeSyntax? GetAttribute(PropertyDeclarationSyntax propertyDecl, SemanticModel semanticModel, string attributeName)
    {
        if (propertyDecl.AttributeLists.Count == 0)
            return null;

        var targetName = attributeName.Replace("Attribute", "");

        return propertyDecl.AttributeLists
            .SelectMany(al => al.Attributes)
            .FirstOrDefault(attr =>
            {
                var attributeNameText = attr.Name.ToString();

                return attributeNameText == attributeName ||
                       attributeNameText == targetName ||
                       attributeNameText.EndsWith("." + attributeName) ||
                       attributeNameText.EndsWith("." + targetName);
            });
    }
}
