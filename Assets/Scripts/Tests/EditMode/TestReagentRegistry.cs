using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using SS3D.Systems.Substances;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// A throwaway <see cref="ReagentRegistry"/> holding plain reagents by id, for tests of mixtures and recipes, which go by
/// registry index. Dispose destroys what it made.
/// </summary>
public sealed class TestReagentRegistry : IDisposable
{
    private readonly List<Object> _made = new();

    public TestReagentRegistry(params string[] ids)
    {
        Registry = ScriptableObject.CreateInstance<ReagentRegistry>();
        _made.Add(Registry);
        var definitions = new ReagentDefinition[ids.Length];
        for (int i = 0; i < ids.Length; i++)
        {
            definitions[i] = ScriptableObject.CreateInstance<ReagentDefinition>();
            definitions[i].name = ids[i];
            SetField(definitions[i], "_id", ids[i]);
            _made.Add(definitions[i]);
        }

        SetField(Registry, "_definitions", definitions);
    }

    public ReagentRegistry Registry { get; }

    /// <summary>The index of a reagent this holds; fails the test for one it doesn't.</summary>
    public ushort this[string id]
    {
        get
        {
            Assert.That(Registry.TryGetIndex(id, out ushort index), Is.True, id);
            return index;
        }
    }

    public MixtureEntry Entry(string id, float volumeMl) => new(this[id], volumeMl);

    public void Dispose()
    {
        foreach (Object made in _made)
        {
            if (made != null)
            {
                Object.DestroyImmediate(made);
            }
        }

        _made.Clear();
    }

    public static void SetField(object target, string fieldName, object value)
    {
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(field, $"Missing field {fieldName} on {target.GetType().Name}");
        field.SetValue(target, value);
    }
}
