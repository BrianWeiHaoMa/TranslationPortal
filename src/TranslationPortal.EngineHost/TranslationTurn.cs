namespace TranslationPortal.EngineHost;

/// <summary>
/// How one user turn is framed for the translation model, from the chat template its own file carries
/// (<c>tokenizer.chat_template</c>): Hy-MT2 and Hy-MT3 mark a turn with different control tokens, and a model given the
/// other's markers reads them as text. <paramref name="NamingRule"/> enables the Hy-MT2-verified context placement and
/// glossary rule only for models carrying Hy-MT2's own chat template.
/// </summary>
public sealed record TranslationTurn(string Start, string End, bool NamingRule = false)
{
    public const string TemplateKey = "tokenizer.chat_template";
    public const string ArchitectureKey = "general.architecture";

    /// <summary>Hy-MT2's turn: <c>'&lt;|startoftext|&gt;' + content + '&lt;|extra_0|&gt;'</c> in its template.</summary>
    public static readonly TranslationTurn HyMt2 = new("<|startoftext|>", "<|extra_0|>", NamingRule: true);

    /// <summary>Hy-MT3's turn with no system message, then the generation prompt.</summary>
    public static readonly TranslationTurn HyMt3 = new("<｜hy_begin▁of▁sentence｜><｜hy_User｜>", "<｜hy_Assistant｜>");

    /// <summary>Turn for a non-Hunyuan test model with no chat template: Hy-MT2's markers without its naming rule.</summary>
    public static readonly TranslationTurn TemplateLess = HyMt2 with { NamingRule = false };

    /// <summary>
    /// The turn the model's metadata names, or null when its template is one no build knows, or a Hunyuan model carries
    /// none: guessing would frame the request as text. A model of another architecture with no template (the checks'
    /// small test model) takes <see cref="TemplateLess"/>.
    /// </summary>
    public static TranslationTurn? Of(IReadOnlyDictionary<string, string> metadata)
    {
        if (!metadata.TryGetValue(TemplateKey, out var template))
        {
            return metadata.TryGetValue(ArchitectureKey, out var architecture) && architecture.StartsWith("hunyuan", StringComparison.Ordinal)
                ? null
                : TemplateLess;
        }

        if (template.Contains("<｜hy_begin▁of▁sentence｜>", StringComparison.Ordinal) &&
            template.Contains("<｜hy_User｜>", StringComparison.Ordinal) && template.Contains("<｜hy_Assistant｜>", StringComparison.Ordinal))
        {
            return HyMt3;
        }

        return template.Contains("'<|startoftext|>' + content + '<|extra_0|>'", StringComparison.Ordinal) ? HyMt2 : null;
    }

    /// <summary>
    /// The request as the tokenizer is given it: the markers parsed as control tokens, and the prompt, which holds the
    /// user's context and the conversation, always as literal text, so a marker written in it frames nothing.
    /// </summary>
    public IReadOnlyList<(string Text, bool Special)> Segments(string prompt) => [(Start, true), (prompt, false), (End, true)];
}
