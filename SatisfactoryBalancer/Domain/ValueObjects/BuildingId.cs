namespace SatisfactoryBalancer.Domain.ValueObjects;

public record BuildingId(string Value)
{
    public override string ToString() => Value;
}
