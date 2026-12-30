using System.Xml.Linq;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>What veraPDF concluded on one file: the profile it applied, whether the file complies, and each rule it failed.</summary>
public sealed record VeraPdfReport(string Profile, bool IsCompliant, IReadOnlyList<string> FailedRules)
{
    /// <summary>Reads veraPDF's XML report (machine-readable report, one job).</summary>
    public static VeraPdfReport Parse(XDocument report)
    {
        var validation = report.Descendants("validationReport").SingleOrDefault()
            ?? throw new InvalidOperationException("veraPDF did not validate the file: " + report.Descendants("taskException").FirstOrDefault()?.Value);
        var failed = validation.Descendants("rule")
            .Where(rule => (string?)rule.Attribute("status") == "failed")
            .Select(rule => $"{rule.Attribute("specification")?.Value} {rule.Attribute("clause")?.Value}-{rule.Attribute("testNumber")?.Value} "
                + $"({rule.Attribute("failedChecks")?.Value} failed): {rule.Element("description")?.Value.Trim()}"
                + string.Concat(rule.Elements("check").Take(2).Select(check => " | " + check.Element("context")?.Value.Trim())))
            .ToList();
        return new VeraPdfReport(validation.Attribute("profileName")?.Value ?? "", (string?)validation.Attribute("isCompliant") == "true", failed);
    }

    public override string ToString() => $"{Profile}: {(IsCompliant ? "compliant" : "not compliant")}" + string.Concat(FailedRules.Select(rule => "\n  " + rule));
}
