namespace Pragmatic.Persistence.Sql.Core.Tests.SeenProjections;

/// <summary>A DTO without [MapFrom]: the runtime path reads it only through the projection the generator saw where the Select is written.</summary>
public sealed class PlainOrderDto
{
    public string Number { get; set; } = "";

    public decimal Total { get; set; }
}
