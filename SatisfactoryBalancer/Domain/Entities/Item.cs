using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Domain.Entities;

public class Item
{
    public ItemId Id { get; }
    public string Name { get; }
    public bool IsFluid { get; }
    public int Tier { get; }
    public int? StackSize { get; }

    public Item(ItemId id, string name, bool isFluid, int tier, int? stackSize)
    {
        Id = id;
        Name = name;
        IsFluid = isFluid;
        Tier = tier;
        StackSize = stackSize;
    }

    public override string ToString() => Name;
}
