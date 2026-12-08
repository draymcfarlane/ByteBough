using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;

namespace ByteBough.Core.Suggestions;

/// <summary>Shows suggestions in Explorer too: "Duplicate", "Likely version" and "Old download" labels on your files.</summary>
public static class SuggestionLabels
{
    /// <summary>
    /// Puts <paramref name="result"/>'s labels on its nodes. Labels from an earlier result go back to what they
    /// replaced first, so a file that's no longer suggested doesn't keep saying it is. Call it on the thread
    /// that shows the tree.
    /// </summary>
    public static void Apply(SuggestionsResult result)
    {
        var stack = new Stack<ScanNode>();
        stack.Push(result.Root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node.Label.Original is { } original)
            {
                node.Label = original;
            }

            if (node.Label.Kind != LabelKind.System)
            {
                foreach (var child in node.Children)
                {
                    stack.Push(child);
                }
            }
        }

        foreach (var (node, label) in result.Labels)
        {
            var current = node.Label;
            if (current.Kind == LabelKind.YourFiles)
            {
                node.Label = label with { Selectable = current.Selectable, Original = current };
            }
        }
    }
}
