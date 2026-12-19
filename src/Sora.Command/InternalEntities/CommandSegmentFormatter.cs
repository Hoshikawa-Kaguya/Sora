using System.Globalization;
using System.Text;
using Sora.Entities.Segments;

namespace Sora.Command.InternalEntities;

/// <summary>
///     Result of inspecting the first non-whitespace, non-reply segment of a message for leading addressing.
/// </summary>
internal enum LeadingAddressing
{
    /// <summary>The message does not start with a mention segment.</summary>
    None,

    /// <summary>The leading mention targets the bot account.</summary>
    Self,

    /// <summary>The leading mention targets another user, <c>@all</c>, or cannot be verified against <c>SelfId</c>.</summary>
    Other
}

/// <summary>
///     Inspects leading addressing and formats received message bodies into read-only segment token strings for
///     <see cref="CommandManager" /> matching.
/// </summary>
internal static class CommandSegmentFormatter
{
    /// <summary>
    ///     Resolves the leading addressing state of <paramref name="body" />. Leading whitespace text segments and
    ///     reply segments are skipped; only the first remaining segment determines whether the message addresses the
    ///     bot, someone else, or nobody in particular. Subsequent mentions after a leading self-mention are treated
    ///     as command arguments.
    /// </summary>
    /// <param name="body">The immutable received message snapshot.</param>
    /// <param name="selfId">The current bot account ID.</param>
    /// <returns>The resolved <see cref="LeadingAddressing" /> state.</returns>
    internal static LeadingAddressing ResolveLeadingAddressing(ReceivedMessageBody body, UserId selfId)
    {
        foreach (Segment segment in body.Segments)
            switch (segment)
            {
                case ReplySegment:
                case TextSegment text when string.IsNullOrWhiteSpace(text.Text):
                    continue;
                case MentionSegment mention:
                    return selfId != default && mention.Target == selfId
                        ? LeadingAddressing.Self
                        : LeadingAddressing.Other;
                case MentionAllSegment:
                    return LeadingAddressing.Other;
                default:
                    return LeadingAddressing.None;
            }

        return LeadingAddressing.None;
    }

    /// <summary>
    ///     Formats every segment in <paramref name="body" /> in order into a trimmed match string, keeping
    ///     <see cref="TextSegment" /> content verbatim and replacing non-text segments with lowercase bracketed tokens.
    /// </summary>
    /// <param name="body">The immutable received message snapshot.</param>
    /// <returns>The formatted and trimmed match input string.</returns>
    internal static string FormatAllSegments(ReceivedMessageBody body)
    {
        if (body.Count == 0) return string.Empty;

        StringBuilder builder = new();
        foreach (Segment segment in body.Segments)
            AppendSegment(builder, segment);

        return builder.ToString().Trim();
    }

    private static void AppendSegment(StringBuilder builder, Segment segment)
    {
        switch (segment)
        {
            case TextSegment text:
                builder.Append(text.Text);
                break;
            case MentionSegment mention:
                builder.Append(CultureInfo.InvariantCulture, $"[@{(long)mention.Target}]");
                break;
            case MentionAllSegment:
                builder.Append("[@all]");
                break;
            case ImageSegment:
                builder.Append("[image]");
                break;
            case AudioSegment:
                builder.Append("[audio]");
                break;
            case VideoSegment:
                builder.Append("[video]");
                break;
            case FileSegment:
                builder.Append("[file]");
                break;
            case FaceSegment:
                builder.Append("[face]");
                break;
            case ReplySegment:
                builder.Append("[reply]");
                break;
            case ForwardSegment:
                builder.Append("[forward]");
                break;
            case MarketFaceSegment:
                builder.Append("[market_face]");
                break;
            case LightAppSegment:
                builder.Append("[light_app]");
                break;
            case XmlSegment:
                builder.Append("[xml]");
                break;
            case MarkdownSegment:
                builder.Append("[markdown]");
                break;
            default:
                builder.Append('[');
                builder.Append(ToSnakeCase(segment.Type.ToString()));
                builder.Append(']');
                break;
        }
    }

    private static string ToSnakeCase(string name)
    {
        if (string.IsNullOrEmpty(name)) return "unknown";

        StringBuilder builder = new(name.Length + 4);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (char.IsUpper(c))
            {
                if (i > 0) builder.Append('_');
                builder.Append(char.ToLowerInvariant(c));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }
}
