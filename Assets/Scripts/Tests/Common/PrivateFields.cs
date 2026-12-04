using System;
using System.Reflection;
using NUnit.Framework;

namespace SS3D.Tests
{
    /// <summary>
    /// Sets a private field by name for a test. A FishNet 4 <c>SyncVar&lt;T&gt;</c> field holds the value rather than
    /// being it, so for one of those the helper sets <c>.Value</c>; off the network that only sets the initial value
    /// and raises no OnChange, as writing a FishNet 3 SyncVar field directly did.
    /// </summary>
    public static class PrivateFields
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        public static void Set(object target, string fieldName, object value)
        {
            FieldInfo field = Find(target.GetType(), fieldName);
            Assert.IsNotNull(field, $"{target.GetType().Name}.{fieldName}");
            if (IsSyncVar(field.FieldType))
            {
                object syncVar = field.GetValue(target);
                Assert.IsNotNull(syncVar, $"{target.GetType().Name}.{fieldName} SyncVar");
                field.FieldType.GetProperty("Value").SetValue(syncVar, value);
                return;
            }

            field.SetValue(target, value);
        }

        public static object Get(object target, string fieldName)
        {
            FieldInfo field = Find(target.GetType(), fieldName);
            Assert.IsNotNull(field, $"{target.GetType().Name}.{fieldName}");
            object raw = field.GetValue(target);
            return IsSyncVar(field.FieldType) ? field.FieldType.GetProperty("Value").GetValue(raw) : raw;
        }

        private static FieldInfo Find(Type type, string fieldName)
        {
            for (Type t = type; t != null; t = t.BaseType)
            {
                FieldInfo field = t.GetField(fieldName, Flags | BindingFlags.DeclaredOnly);
                if (field != null)
                {
                    return field;
                }
            }

            return null;
        }

        private static bool IsSyncVar(Type type) =>
            type.IsGenericType && type.GetGenericTypeDefinition().FullName == "FishNet.Object.Synchronizing.SyncVar`1";
    }
}
