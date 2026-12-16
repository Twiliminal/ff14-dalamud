using System.Reflection;
using System.Runtime.InteropServices;

namespace KeyboundAuto.Input;

/// <summary>
/// Reads the SDK's explicit field-layout metadata. It never asks the interop marshaler
/// to size or marshal the containing type (notably the large AtkStage structure).
/// </summary>
public static class NativeFieldLayout
{
    public static int OffsetOf<T>(string fieldName) where T : unmanaged => OffsetOf(typeof(T), fieldName);

    public static int OffsetOf(Type declaringType, string fieldName)
    {
        ArgumentNullException.ThrowIfNull(declaringType);
        ArgumentException.ThrowIfNullOrEmpty(fieldName);
        var field = declaringType.GetField(fieldName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (field == null)
            throw new InvalidOperationException($"SDK layout field '{declaringType.FullName}.{fieldName}' is missing.");
        if (!declaringType.IsExplicitLayout)
            throw new InvalidOperationException($"SDK type '{declaringType.FullName}' has no explicit layout for field '{fieldName}'.");
        var layout = field.GetCustomAttribute<FieldOffsetAttribute>(inherit: false);
        if (layout == null || layout.Value < 0)
            throw new InvalidOperationException($"SDK field '{declaringType.FullName}.{fieldName}' has no valid explicit FieldOffsetAttribute.");
        return layout.Value;
    }
}
