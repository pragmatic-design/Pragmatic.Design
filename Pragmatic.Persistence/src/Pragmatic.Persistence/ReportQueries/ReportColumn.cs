namespace Pragmatic.Persistence.ReportQueries;

/// <summary>A column of a report query's result: its name and the type of its values.</summary>
/// <param name="Name">The group's name or the aggregate's alias.</param>
/// <param name="Type"><c>text</c>, <c>integer</c>, <c>decimal</c>, <c>date</c>, <c>boolean</c> or <c>guid</c>; an enum answers its name, as <c>text</c>.</param>
public sealed record ReportColumn(string Name, string Type);
