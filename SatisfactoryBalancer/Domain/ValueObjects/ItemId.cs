namespace SatisfactoryBalancer.Domain.ValueObjects;

public record ItemId(string Value)
{
    public override string ToString() => Value;
}
