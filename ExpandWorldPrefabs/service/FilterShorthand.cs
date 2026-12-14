using System.Collections.Generic;
using System.IO;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Service;

// Normalize YAML mapping keys, not indentation or text inside scalar values.
// Existing list forms and object anchors/aliases are passed through unchanged.
internal sealed class FilterShorthand(string yaml) : IParser
{
  private readonly IParser parser = new Parser(new StringReader(yaml));
  private readonly Queue<ParsingEvent> events = new();
  public ParsingEvent? Current { get; private set; }

  public bool MoveNext()
  {
    if (events.Count == 0 && (parser.Current != null || parser.MoveNext()))
    {
      if (parser.Current is MappingStart) ReadNode();
      else events.Enqueue(parser.Consume<ParsingEvent>());
    }
    Current = events.Count == 0 ? null : events.Dequeue();
    return Current != null;
  }

  private void ReadNode(bool key = false)
  {
    var node = parser.Consume<ParsingEvent>();
    if (node is Scalar scalar)
    {
      var text = IsEmpty(scalar) ? "null" : key && IsShorthand(scalar) ? scalar.Value + "s" : scalar.Value;
      if (text != scalar.Value || key && !scalar.IsKey)
        node = new Scalar(scalar.Anchor, scalar.Tag, text, scalar.Style, scalar.IsPlainImplicit, scalar.IsQuotedImplicit, scalar.Start, scalar.End, key);
    }
    events.Enqueue(node);
    if (node is not MappingStart && node is not SequenceStart) return;
    while (parser.Current is not (MappingEnd or SequenceEnd))
    {
      var shorthand = node is MappingStart && IsShorthand(parser.Current);
      if (node is MappingStart) ReadNode(key: true);
      var wrap = shorthand && (parser.Current is AnchorAlias || parser.Current is Scalar value && !IsEmpty(value));
      if (wrap) events.Enqueue(new SequenceStart(AnchorName.Empty, TagName.Empty, true, SequenceStyle.Block));
      ReadNode();
      if (wrap) events.Enqueue(new SequenceEnd());
    }
    events.Enqueue(parser.Consume<ParsingEvent>());
  }

  private static bool IsShorthand(ParsingEvent? node) => node is Scalar { Value: "filter" or "bannedFilter" };
  private static bool IsEmpty(Scalar value) => value.Value.Length == 0 && value.Style == ScalarStyle.Plain && value.Tag.IsEmpty;
}
