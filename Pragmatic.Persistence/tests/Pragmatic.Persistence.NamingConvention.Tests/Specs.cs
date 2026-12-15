using Pragmatic.Specification;

namespace PragmaticNaming.Tests;

/// <summary>The reads the engines translate: each filters on a member whose column or field the convention renamed.</summary>
public static class Specs
{
    public static Specification<StockLine> StockOf(string productCode) => Spec<StockLine>.Where(s => s.ProductCode == productCode);

    public static Specification<ReviewLine> ReviewsOf(string productCode) => Spec<ReviewLine>.Where(r => r.ProductCode == productCode);
}
