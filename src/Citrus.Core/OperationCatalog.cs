namespace Citrus.Core;

public sealed class OperationCatalog
{
    private readonly OperationDescriptor[] distinctOperations;
    private readonly Dictionary<string, IConversionEngine[]> enginesByOperation;

    public OperationCatalog(IEnumerable<IConversionEngine> engines)
    {
        var allEngines = engines.ToArray();
        distinctOperations = allEngines.SelectMany(engine => engine.Operations)
            .DistinctBy(operation => operation.Id)
            .ToArray();
        enginesByOperation = distinctOperations.ToDictionary(
            operation => operation.Id,
            operation => allEngines.Where(engine => engine.Operations.Any(supported => supported.Id == operation.Id)).ToArray(),
            StringComparer.Ordinal);
    }

    public IReadOnlyList<OperationDescriptor> GetOperations(IReadOnlyList<string> paths, OperationMode mode)
    {
        if (paths.Count == 0) return [];
        return distinctOperations
            .Where(operation => operation.Mode == mode)
            .Where(operation => operation.IsGroup
                ? Supports(operation, paths)
                : paths.All(path => Supports(operation, [path])))
            .ToArray();
    }

    private bool Supports(OperationDescriptor operation, IReadOnlyList<string> paths) =>
        enginesByOperation.TryGetValue(operation.Id, out var candidates) &&
        candidates.Any(engine => engine.CanExecute(new(operation, paths, new(), null)));
}
