using Caldril.Core;

namespace Caldril.Source;

public sealed record SourceDocument(SourceId Id, string Path, SourceText Text);
