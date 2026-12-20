#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using SS3D.Attributes;
using SS3D.Logging;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// Server: the All fields tab (Documents/architecture/2026-12_admin-inspector.md, Decision 2). Reflects over every
    /// component on a target and its children and lists each <c>SyncVar&lt;T&gt;</c> (synced), each synced collection (its
    /// count) and each serialized or public field of a simple type (server-only). A field is editable only with
    /// <see cref="AdminEditableAttribute"/>, through its setter. Reflection is cached per type.
    /// </summary>
    public static class InspectorFieldReader
    {
        public const int MaxRowsPerComponent = 60;
        public const int MaxRowsPerTarget = 400;
        public const int MaxComponents = 48;
        private const int MaxValueLength = 96;

        private static readonly Dictionary<Type, FieldPlan[]> Plans = new();

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Plans.Clear();
            return 0;
        }

        /// <summary>One section per component, until the target's caps run out. A tile (no root) has none.</summary>
        public static void Build(GameObject root, InspectBuilder builder)
        {
            if (root == null)
            {
                return;
            }

            List<Component> components = new();
            root.GetComponentsInChildren(true, components);
            int total = 0;
            int fields = 0;
            int sections = 0;
            // The index in the component list is the key's, so a key names the same component while the target keeps its shape.
            for (int index = 0; index < components.Count; index++)
            {
                Component component = components[index];
                if (component == null)
                {
                    continue;
                }

                FieldPlan[] plans = PlanFor(component.GetType());
                if (plans.Length == 0)
                {
                    continue;
                }

                fields += plans.Length;
                if (sections >= MaxComponents || total >= MaxRowsPerTarget)
                {
                    continue;
                }

                string title = component.gameObject == root
                    ? component.GetType().Name
                    : $"{component.GetType().Name} ({component.gameObject.name})";
                InspectSectionBuilder section = builder.Section(title, "cube", null);
                sections++;
                int budget = Math.Min(MaxRowsPerComponent, MaxRowsPerTarget - total);
                foreach (FieldPlan plan in plans)
                {
                    if (section.Count >= budget)
                    {
                        section.Omitted = plans.Length - section.Count;
                        break;
                    }

                    plan.Emit(component, index, section);
                }

                total += section.Count;
            }

            builder.FieldCount = fields;
        }

        /// <summary>The fields listed for <paramref name="type"/>, base classes first; tests read it.</summary>
        public static FieldPlan[] PlanFor(Type type)
        {
            if (Plans.TryGetValue(type, out FieldPlan[] cached))
            {
                return cached;
            }

            List<Type> chain = new();
            for (Type t = type; t != null && t != typeof(MonoBehaviour) && t != typeof(Component) && t.Assembly != typeof(MonoBehaviour).Assembly; t = t.BaseType)
            {
                // FishNet's own NetworkBehaviour fields are plumbing, not state.
                if (t.Namespace != null && t.Namespace.StartsWith("FishNet", StringComparison.Ordinal))
                {
                    break;
                }

                chain.Insert(0, t);
            }

            List<FieldPlan> plans = new();
            foreach (Type t in chain)
            {
                foreach (FieldInfo field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    FieldPlan plan = FieldPlan.TryCreate(field);
                    if (plan != null)
                    {
                        plans.Add(plan);
                    }
                }
            }

            cached = plans.ToArray();
            Plans[type] = cached;
            return cached;
        }

        /// <summary>A value as one short line: numbers invariant, objects by name, long text cut.</summary>
        public static string Format(object value)
        {
            string text = value switch
            {
                null => "null",
                Object unityObject => unityObject == null ? "null" : unityObject.name,
                bool b => b ? "true" : "false",
                float f => InspectFormat.Number(f),
                double d => InspectFormat.Number((float)d),
                Vector3 v => InspectFormat.Position(v),
                Vector2 v => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.##}, {1:0.##}", v.x, v.y),
                Vector2Int v => $"{v.x}, {v.y}",
                Vector3Int v => $"{v.x}, {v.y}, {v.z}",
                Color c => "#" + ColorUtility.ToHtmlStringRGBA(c),
                IFormattable formattable => formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
                _ => value.ToString(),
            };
            return text.Length > MaxValueLength ? text.Substring(0, MaxValueLength - 1) + "…" : text;
        }

        public static string KeyFor(int componentIndex, string fieldName) => $"f:{componentIndex}:{fieldName}";

        internal static bool IsSimple(Type type) =>
            type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(Vector2) || type == typeof(Vector3)
            || type == typeof(Vector2Int) || type == typeof(Vector3Int) || type == typeof(Color) || typeof(Object).IsAssignableFrom(type);

        internal static bool IsEditableType(Type type) =>
            type == typeof(bool) || type == typeof(int) || type == typeof(float) || type.IsEnum || type == typeof(string);
    }

    public enum FieldPlanKind : byte
    {
        Plain = 0,
        SyncVar = 1,
        SyncCollection = 2,
    }

    /// <summary>How one field of a type is read, and written when it is <see cref="AdminEditableAttribute"/>.</summary>
    public sealed class FieldPlan
    {
        /// <summary>The widest an int field may be set to either side of zero: a float holds it exactly and an int doesn't wrap.</summary>
        private const float MaxIntEdit = 2_000_000_000f;

        private FieldInfo _field;
        private PropertyInfo _inner;
        private MethodInfo _setter;
        private AdminEditableAttribute _editable;

        /// <summary>The field's name; an auto-property's backing field reads as the property.</summary>
        public string Name { get; private set; }
        public FieldPlanKind Kind { get; private set; }
        /// <summary>The value's type: a SyncVar's T, a plain field's own type, int for a collection's count.</summary>
        public Type ValueType { get; private set; }
        public bool IsEditable => _setter != null;
        /// <summary>Why an <see cref="AdminEditableAttribute"/> couldn't bind; null when it bound or there was none.</summary>
        public string BindError { get; private set; }

        internal static FieldPlan TryCreate(FieldInfo field)
        {
            if (field.IsStatic)
            {
                return null;
            }

            Type type = field.FieldType;
            string name = field.Name;
            if (name.StartsWith("<", StringComparison.Ordinal) && name.IndexOf('>') > 1)
            {
                name = name.Substring(1, name.IndexOf('>') - 1);
            }

            FieldPlan plan = new() { _field = field, Name = name };
            if (IsSyncVar(type))
            {
                plan.Kind = FieldPlanKind.SyncVar;
                plan.ValueType = type.GetGenericArguments()[0];
                plan._inner = type.GetProperty("Value", BindingFlags.Instance | BindingFlags.Public);
            }
            else if (IsSyncCollection(type))
            {
                plan.Kind = FieldPlanKind.SyncCollection;
                plan.ValueType = typeof(int);
                plan._inner = type.GetProperty("Count", BindingFlags.Instance | BindingFlags.Public);
            }
            else if ((field.IsPublic || field.IsDefined(typeof(SerializeField), false)) && InspectorFieldReader.IsSimple(type))
            {
                plan.Kind = FieldPlanKind.Plain;
                plan.ValueType = type;
            }
            else
            {
                return null;
            }

            if (plan.Kind != FieldPlanKind.Plain && plan._inner == null)
            {
                return null;
            }

            plan._editable = field.GetCustomAttribute<AdminEditableAttribute>();
            if (plan._editable != null)
            {
                plan.Bind(field.DeclaringType);
            }

            return plan;
        }

        /// <summary>The field's value, read through a SyncVar's Value or a collection's Count.</summary>
        public object Read(Component component)
        {
            object raw = _field.GetValue(component);
            if (Kind == FieldPlanKind.Plain || raw == null)
            {
                return raw;
            }

            return _inner.GetValue(raw);
        }

        internal void Emit(Component component, int componentIndex, InspectSectionBuilder section)
        {
            object value;
            try
            {
                value = Read(component);
            }
            catch (Exception e)
            {
                section.Text(Name, "unreadable: " + e.GetType().Name, ValueType.Name);
                return;
            }

            InspectRowFlags origin = Kind == FieldPlanKind.Plain ? InspectRowFlags.ServerOnly : InspectRowFlags.Synced;
            string hint = Kind == FieldPlanKind.SyncCollection ? "count" : ValueType.Name;
            if (!IsEditable)
            {
                section.Raw(new InspectRow { Type = InspectRowType.Text, Label = Name, Value = InspectorFieldReader.Format(value), Hint = hint, Flags = origin }, null);
                return;
            }

            InspectEdit edit = MakeEdit(component, componentIndex);
            InspectRow row = new()
            {
                Type = edit.Type,
                Label = Name,
                Hint = hint,
                Flags = origin,
                Min = edit.Min,
                Max = edit.Max,
                Options = edit.Options,
                Value = edit.Type switch
                {
                    InspectRowType.Toggle => (bool)value ? "1" : "0",
                    InspectRowType.Choice => ((int)edit.Read()).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    _ => InspectorFieldReader.Format(value),
                },
            };
            section.Raw(row, edit);
        }

        /// <summary>The edit behind an editable field's row; values travel as the row type sends them.</summary>
        internal InspectEdit MakeEdit(Component component, int componentIndex)
        {
            Type type = ValueType;
            InspectEdit edit = new()
            {
                Key = InspectorFieldReader.KeyFor(componentIndex, Name),
                Label = Name,
                Min = _editable.Min,
                Max = _editable.Max,
            };

            if (type == typeof(bool))
            {
                edit.Type = InspectRowType.Toggle;
                edit.Read = () => Read(component);
                edit.Write = v => Invoke(component, v);
            }
            else if (type.IsEnum)
            {
                Array values = Enum.GetValues(type);
                string[] names = new string[values.Length];
                for (int i = 0; i < values.Length; i++)
                {
                    names[i] = values.GetValue(i).ToString();
                }

                edit.Type = InspectRowType.Choice;
                edit.Options = names;
                edit.Read = () => Array.IndexOf(values, Read(component));
                edit.Write = v => Invoke(component, values.GetValue((int)v));
            }
            else if (type == typeof(int))
            {
                // [AdminEditable]'s bounds default to the float extremes, which an int can't hold.
                edit.Type = InspectRowType.Number;
                edit.Min = Math.Max(edit.Min, -MaxIntEdit);
                edit.Max = Math.Min(edit.Max, MaxIntEdit);
                edit.Read = () => (float)(int)Read(component);
                edit.Write = v => Invoke(component, (int)Math.Round(Math.Clamp((float)v, -MaxIntEdit, MaxIntEdit)));
            }
            else if (type == typeof(float))
            {
                edit.Type = InspectRowType.Number;
                edit.Read = () => (float)Read(component);
                edit.Write = v => Invoke(component, (float)v);
            }
            else
            {
                edit.Type = InspectRowType.Text;
                edit.Read = () => (string)Read(component) ?? string.Empty;
                edit.Write = v => Invoke(component, (string)v);
            }

            return edit;
        }

        private void Invoke(Component component, object value)
        {
            _setter.Invoke(component, new[] { value });
        }

        private void Bind(Type declaring)
        {
            if (Kind == FieldPlanKind.SyncCollection || !InspectorFieldReader.IsEditableType(ValueType))
            {
                Refuse($"{ValueType.Name} can't be edited; use bool, int, float, an enum or string");
                return;
            }

            MethodInfo setter = null;
            for (Type t = declaring; t != null && setter == null; t = t.BaseType)
            {
                foreach (MethodInfo method in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    ParameterInfo[] parameters = method.GetParameters();
                    if (method.Name == _editable.Setter && parameters.Length == 1 && parameters[0].ParameterType == ValueType)
                    {
                        setter = method;
                        break;
                    }
                }
            }

            if (setter == null)
            {
                Refuse($"no method {_editable.Setter}({ValueType.Name}) on {declaring.Name}");
                return;
            }

            _setter = setter;
        }

        private void Refuse(string reason)
        {
            BindError = reason;
            Log.Warning(typeof(InspectorFieldReader), "[AdminEditable] on {type}.{field} shows read-only: {reason}", Logs.ServerOnly,
                _field.DeclaringType?.Name, _field.Name, reason);
        }

        private static bool IsSyncVar(Type type) =>
            type.IsGenericType && type.GetGenericTypeDefinition().FullName == "FishNet.Object.Synchronizing.SyncVar`1";

        private static bool IsSyncCollection(Type type)
        {
            for (Type t = type; t != null; t = t.BaseType)
            {
                if (t.FullName == "FishNet.Object.Synchronizing.Internal.SyncBase")
                {
                    return typeof(IEnumerable).IsAssignableFrom(type) || type.GetProperty("Count") != null;
                }
            }

            return false;
        }
    }
}
