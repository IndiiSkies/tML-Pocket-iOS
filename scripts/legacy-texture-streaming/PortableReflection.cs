using System.Reflection;

namespace LegacyTextureStreaming;

public static class PortableReflection
{
    // Older tML assumes CoreCLR's former m_invocationFlags field. Follow
    // upstream's newer invoker path, while allowing Mono's direct invocation.
    public static void ResetStaticMembers(Type type, bool recursive)
    {
        if (type.TypeInitializer is { } constructor)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            object owner = constructor.GetType().GetProperty("Invoker", flags)?.GetValue(constructor) ?? constructor;
            var field = owner.GetType().GetField("_invocationFlags", flags) ?? owner.GetType().GetField("m_invocationFlags", flags);
            object? previous = field?.GetValue(owner);
            try
            {
                if (field != null)
                    field.SetValue(owner, field.FieldType.IsEnum ? Enum.ToObject(field.FieldType, 0) : Convert.ChangeType(0, field.FieldType));
                constructor.Invoke(null, null);
            }
            finally
            {
                if (field != null) field.SetValue(owner, previous);
            }
        }
        if (recursive)
            foreach (var nested in type.GetNestedTypes()) ResetStaticMembers(nested, true);
    }
}
