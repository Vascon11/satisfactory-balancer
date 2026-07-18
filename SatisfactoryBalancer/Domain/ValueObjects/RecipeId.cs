namespace SatisfactoryBalancer.Domain.ValueObjects;

public record RecipeId(string Value)
{
    public override string ToString() => Value;
}
