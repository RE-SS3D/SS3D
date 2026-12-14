using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Small interface for containers that can only store things and/or remove them under special conditions.
/// Think about the belt that needs a jumpsuit: when the jumpsuit comes off, <see cref="SS3D.Systems.Inventory.Containers.DependentSlots"/> drops it.
/// </summary>
public interface IStorageCondition
{
    public bool CanStore(AttachedContainer container, Item item);

    public bool CanRemove(AttachedContainer container, Item item);
}
