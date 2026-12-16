using TranslationPortal.Engines;
using TranslationPortal.EngineHost;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The engine host's translation (G17, Composition Engines): the text its own code builds for the model, and the real
/// host over llama.cpp's model-format file for tests (R8).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class EngineHostTranslationTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(60);

    private static readonly Lazy<EnglishFrontEnd> FrontEnd = new(EnglishFrontEnd.Load);

    private static readonly EngineHostRequest Request = new(
        1, EngineHostWire.Translate, Text: "まだ探している", From: "ja", To: "en",
        Context: "My friend ミカ is always called Captain M in English.",
        Conversation:
        [
            new(EngineHostTurn.Outgoing, "ミカはどこ？", "Where is Captain M?"),
            new(EngineHostTurn.Incoming, "Has your sister found her keys?"),
            new(EngineHostTurn.Incoming, "She went left.", "左に行った。"),
        ]);

    [Fact]
    public void The_model_is_given_the_context_then_each_turn_in_order_with_its_direction_and_texts_then_the_text_and_its_languages()
    {
        var text = Prompt(Request)!;

        // A stock translate-this-sentence prompt would hold only the last two.
        string[] inOrder =
        [
            "My friend ミカ is always called Captain M in English.",
            "Outgoing, said: ミカはどこ？",
            "Outgoing, translated: Where is Captain M?",
            "Incoming, said: Has your sister found her keys?",
            "Incoming, said: She went left.",
            "Incoming, translated: 左に行った。",
            "Japanese text into English",
            "まだ探している",
        ];
        var at = inOrder.Select(part => text.IndexOf(part, StringComparison.Ordinal)).ToArray();
        Assert.All(at, (found, i) => Assert.True(found >= 0, $"The model is not given: {inOrder[i]}"));
        Assert.Equal(at.Order(), at);
        // A turn heard and never translated carries no translation line.
        Assert.Equal(2, text.Split("Incoming, said:").Length - 1);
        Assert.Single(text.Split("Incoming, translated:").Skip(1));
        Assert.EndsWith("\nまだ探している", text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_largest_context_and_conversation_reach_the_model_whole_and_an_empty_context_or_conversation_adds_nothing()
    {
        var context = string.Concat(Enumerable.Repeat("文脈の始まり", 400))[..2_000];
        var turns = Enumerable.Range(0, 8)
            .Select(i => new EngineHostTurn(i % 2 == 0 ? EngineHostTurn.Outgoing : EngineHostTurn.Incoming,
                $"{i}発言" + new string('あ', 246), $"{i}訳" + new string('い', 247)))
            .ToList();

        var largest = Prompt(Request with { Context = context, Conversation = turns })!;
        var bare = Prompt(Request with { Context = "", Conversation = [] })!;

        Assert.Contains(context, largest, StringComparison.Ordinal);
        Assert.All(turns, turn =>
        {
            Assert.Contains(turn.RecognizedText, largest, StringComparison.Ordinal);
            Assert.Contains(turn.TranslatedText!, largest, StringComparison.Ordinal);
        });
        Assert.DoesNotContain("[Background Information]", bare, StringComparison.Ordinal);
        Assert.DoesNotContain("[Recent Conversation]", bare, StringComparison.Ordinal);
        Assert.StartsWith("Please translate the following Japanese text into English.", bare, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("auto", "en", EngineHostTurn.Incoming)]
    [InlineData("ja", "fr", EngineHostTurn.Incoming)]
    [InlineData("ja", "en", "sideways")]
    public void A_language_other_than_the_four_or_a_turn_without_its_direction_builds_nothing(string from, string to, string direction) =>
        Assert.Null(Prompt(Request with { From = from, To = to, Conversation = [new(direction, "words")] }));

    [Theory]
    [InlineData("es", "en", "Spanish text into English")]
    [InlineData("ja", "es", "Japanese text into Spanish")]
    public void Spanish_is_named_as_the_source_and_as_the_target(string from, string to, string named) =>
        Assert.Contains(named, Prompt(Request with { From = from, To = to }), StringComparison.Ordinal);

    // misaki's inline form sets a word's pronunciation, stress or number reading, so the voice would say something
    // other than the text shown.
    [Theory]
    [InlineData("Watch [Kokoro](/kˈOkəɹO/) on the right.", "Watch Kokoro on the right.")]
    [InlineData("[Two](+2) enemies, [3](#a#) more.", "Two enemies, 3 more.")]
    [InlineData("A [[nested](1)](/x/) form.", "A nested form.")]
    [InlineData("  [Hello](-1)  ", "Hello")]
    [InlineData("Brackets [alone] and (alone) stay.", "Brackets [alone] and (alone) stay.")]
    [InlineData("Move [left](then right).", "Move left (then right).")]
    [InlineData("Compare [scores](1❤️2).", "Compare scores (1❤️2).")]
    [InlineData("Use ［gate］（🔥42）.", "Use gate (🔥42).")]
    [InlineData("[It](0.5) is [here]().", "It is here.")]
    [InlineData("Meet at [spawn](2.5) minutes.", "Meet at spawn (2.5) minutes.")]
    // Forms the voice front end's normalization makes: full-width and small brackets, a parenthesized digit, and an emoji
    // it sets aside between the two halves.
    [InlineData("Say ［hello］（/kˈæt/） now.", "Say hello now.")]
    [InlineData("Say [hello]﹙/kˈæt/﹚ now.", "Say hello now.")]
    [InlineData("Say ［hello］⑴ now.", "Say hello now.")]
    [InlineData("Say [hello]😀(/kˈæt/) now.", "Say hello now.")]
    [InlineData("Go ［left］（then right）.", "Go left (then right).")]
    // Full-width brackets that make no form stay as written.
    [InlineData("東京（とうきょう）と［注］です。", "東京（とうきょう）と［注］です。")]
    public void A_reply_holding_the_voice_front_ends_inline_forms_keeps_their_words_and_none_of_the_forms(string reply, string returned) =>
        Assert.Equal(returned, ReplyText.Plain(reply, "ja"));

    [Theory]
    [InlineData("Say ［hello］（/kˈæt/） now.", "Say hello now.")]
    [InlineData("Say ［hello］⑴ now.", "Say hello now.")]
    [InlineData("Say [hello]😀(/kˈæt/) now.", "Say hello now.")]
    [InlineData("Go ［left］（then right）.", "Go left (then right).")]
    [InlineData("Use ［gate］（🔥42）.", "Use gate ( 42).")]
    public void The_voice_front_end_says_the_words_of_what_the_reply_code_returns_and_no_control(string reply, string words)
    {
        var frontEnd = FrontEnd.Value;

        Assert.Equal(frontEnd.Phonemes(words, "af_heart"), frontEnd.Phonemes(ReplyText.Plain(reply, "ja"), "af_heart"));
    }

    // The Japanese and Mandarin front ends read misaki's inline form in a Latin-script run, through the English front end;
    // what the reply code returns holds none, in either script's brackets, and each front end says exactly its words.
    [Theory]
    [InlineData("［Apex］（/ˈeɪpɛks/）で3人倒した。", "ja", "Apexで3人倒した。")]
    [InlineData("[敵](/x/)が［二人］⑴いる。", "ja", "敵が二人いる。")]
    [InlineData("我用[Apex](/x/)打倒了［3］（+1）个人。", "zh", "我用Apex打倒了3个人。")]
    [InlineData("［小心］（左边）。", "zh", "小心 (左边)。")]
    public void The_japanese_and_mandarin_front_ends_say_the_words_of_what_the_reply_code_returns_and_no_control(string reply, string to, string words)
    {
        var english = FrontEnd.Value;
        Func<string, string?> phonemes = to == "ja"
            ? text => JapaneseFrontEnd.Load(english).Phonemes(text, "jf_alpha")
            : text => MandarinFrontEnd.Load(english).Phonemes(text, "zf_xiaobei");

        var plain = ReplyText.Plain(reply, "en");

        Assert.Equal(words, plain);
        Assert.NotNull(phonemes(plain));
        Assert.Equal(phonemes(words), phonemes(plain));
    }

    // "¥" is yen in Japanese and yuan in Mandarin; the voice is not told the source language, so the text says which.
    [Theory]
    [InlineData("It costs ¥500 or ￥20.", "zh", "It costs CN¥500 or CN¥20.")]
    [InlineData("It costs ¥500 or ￥20.", "ja", "It costs ¥500 or ￥20.")]
    [InlineData("The ¥ sign.", "zh", "The ¥ sign.")]
    [InlineData("Pay ¥𝟚 or ¥½.", "zh", "Pay CN¥𝟚 or CN¥½.")]
    [InlineData("Pay JP¥500 or CN¥20.", "zh", "Pay JP¥500 or CN¥20.")]
    [InlineData("It costs 500¥ or 20￥.", "zh", "It costs 500CN¥ or 20CN¥.")]
    [InlineData("It costs 500 ¥ or 20 ￥.", "zh", "It costs 500 CN¥ or 20 CN¥.")]
    [InlineData("It costs 500¥ or 20￥.", "ja", "It costs 500¥ or 20￥.")]
    [InlineData("Pay 500 JP¥ or 20 CN¥.", "zh", "Pay 500 JP¥ or 20 CN¥.")]
    [InlineData("Pay 𝟚¥.", "zh", "Pay 𝟚CN¥.")]
    [InlineData("Pay ￥💰500.", "zh", "Pay CN¥💰500.")]
    [InlineData("5 ＪＰ¥20", "zh", "5 ＪＰ¥20")]
    public void A_yen_sign_from_mandarin_is_written_as_yuan(string reply, string from, string returned) =>
        Assert.Equal(returned, ReplyText.Plain(reply, from));

    [Theory]
    [InlineData("It costs 500¥.", "zh", "en", "It costs 500 yuan.")]
    [InlineData("It costs 500 ￥.", "zh", "en", "It costs 500 yuan.")]
    [InlineData("Pay ￥💰500.", "zh", "en", "Pay 500 yuan.")]
    [InlineData("Hay 5 ¥20 billetes.", "zh", "es", "Hay 5 20 yuanes billetes.")]
    [InlineData("500¥", "zh", "ja", "五百元")]
    [InlineData("Son 500¥.", "zh", "es", "Son 500 yuanes.")]
    [InlineData("We have >10 left.", "ja", "en", "We have greater than 10 left.")]
    [InlineData("We have <10 left.", "ja", "en", "We have less than 10 left.")]
    [InlineData("Price 5€.", "ja", "en", "Price 5 euros.")]
    [InlineData("HPは50 %です", "en", "ja", "HPは50%です")]
    [InlineData("我们还有50 %血", "en", "zh", "我们还有50%血")]
    [InlineData("Queda 50 %.", "en", "es", "Queda 50%.")]
    [InlineData("2🏆1", "en", "en", "2 1")]
    [InlineData("谢谢❤️", "en", "zh", "谢谢")]
    [InlineData("Me quedan 2❤️3⭐", "en", "es", "Me quedan 2 3")]
    public void Reply_normalization_and_front_ends_agree_on_symbols_and_units(string reply, string from, string to, string expectedWords)
    {
        var frontEnds = FrontEnds.Load();
        var plain = ReplyText.Plain(reply, from);
        var voice = to switch { "en" => "af_heart", "ja" => "jf_alpha", "es" => "ef_dora", _ => "zf_xiaobei" };

        Assert.True(frontEnds.CanSay(plain, to));
        Assert.Equal(frontEnds.Phonemes(expectedWords, to, voice), frontEnds.Phonemes(plain, to, voice));
    }

    [Fact]
    public async Task A_translation_model_that_is_not_a_model_fails_the_load_and_the_translation_after_it()
    {
        using var folder = new ScratchFolder();
        var notAModel = folder.File("Hy-MT2-7B-Q4_K_M.gguf");
        await File.WriteAllBytesAsync(notAModel, Enumerable.Range(0, 4096).Select(i => (byte)(i * 31)).ToArray());
        using var host = new RealEngineHost();

        var loaded = await host.Answer(host.Send(EngineHostWire.Load, model: RealEngineHost.TestModel, translationModel: notAModel), Generous);
        var translated = await host.Answer(host.Send(Request), Generous);
        var heard = await host.Answer(host.Send(EngineHostWire.Recognize, language: "en", samples: new float[16_000]), Generous);

        Assert.Equal(EngineHostWire.Causes.LoadFailed, loaded.Cause);
        Assert.Equal(EngineHostWire.Causes.StepFailed, translated.Cause);
        // Neither model is kept from a failed load.
        Assert.Equal(EngineHostWire.Causes.StepFailed, heard.Cause);
    }

    [Fact]
    public async Task Models_in_a_folder_named_in_japanese_load()
    {
        // A Windows account named in Japanese puts %LOCALAPPDATA%, and so the models folder, under such a name.
        using var folder = new ScratchFolder();
        var models = Directory.CreateDirectory(Path.Combine(folder.Path, "ユーザー日本語", "models")).FullName;
        var recognition = Path.Combine(models, "recognition.bin");
        var translation = Path.Combine(models, "translation.gguf");
        File.Copy(RealEngineHost.TestModel, recognition);
        File.Copy(RealEngineHost.TestTranslationModel, translation);
        using var host = new RealEngineHost();

        var loaded = await host.Answer(host.Send(EngineHostWire.Load, model: recognition, translationModel: translation), Generous);

        Assert.Null(loaded.Cause);
    }

    [Fact]
    public async Task A_request_too_large_for_the_translation_context_fails_and_one_that_fits_is_computed_whole()
    {
        using var host = new RealEngineHost();
        var loaded = await host.Answer(
            host.Send(EngineHostWire.Load, model: RealEngineHost.TestModel, translationModel: RealEngineHost.TestTranslationModel), Generous);
        // The test model's tokenizer spells each Japanese character as about three byte tokens: far past the context.
        var tooLarge = Request with { Context = new string('文', 2_000), Conversation = [new(EngineHostTurn.Incoming, new string('話', 4_000))] };
        // About two thousand tokens of English: inside the context, past what the test model was trained on.
        var fits = Request with
        {
            Context = string.Concat(Enumerable.Repeat("The match starts at noon. ", 77)),
            Conversation = [new(EngineHostTurn.Incoming, string.Concat(Enumerable.Repeat("Where did everyone go? ", 174)))],
        };

        var refused = await host.Answer(host.Send(tooLarge), Generous);
        var computed = await host.Answer(host.Send(fits), Generous);

        Assert.Null(loaded.Cause);
        Assert.Equal(EngineHostWire.Causes.DoesNotFit, refused.Cause);
        Assert.Null(refused.Text);
        // Its whole prompt decoded: a reply, or one that reached the bound, never a refusal or a failed computation.
        Assert.True(computed is { Text: not null } or { Cause: EngineHostWire.Causes.ReplyUnended }, $"Answered {computed}.");
    }

    // Each model's own tokenizer.chat_template, as its published GGUF file carries it.
    private const string HyMt2Template = """
        {% set ns = namespace(has_head=true) %}{% set loop_messages = messages %}{% for message in loop_messages %}{% set content = message['content'] %}{% if loop.index0 == 0 %}{% if content == '' %}{% set ns.has_head = false %}{% elif message['role'] == 'system' %}{% set content = '<|startoftext|>' + content + '<|extra_4|>' %}{% endif %}{% endif %}{% if message['role'] == 'user' %}{% if loop.index0 == 1 and ns.has_head %}{% set content = content + '<|extra_0|>' %}{% else %}{% set content = '<|startoftext|>' + content + '<|extra_0|>' %}{% endif %}{% elif message['role'] == 'assistant' %}{% set content = content + '<|eos|>' %}{% endif %}{{ content }}{% endfor %}
        """;

    private const string HyMt3Template = """
        {% if messages[0]['role'] == 'system' %}{% set loop_messages = messages[1:] %}{% set system_message = messages[0]['content'] %}<｜hy_begin▁of▁sentence｜>{{ system_message }}<｜hy_place▁holder▁no▁3｜>{% else %}{% set loop_messages = messages %}<｜hy_begin▁of▁sentence｜>{% endif %}{% for message in loop_messages %}{% if message['role'] == 'user' %}<｜hy_User｜>{{ message['content'] }}{% elif message['role'] == 'assistant' %}<｜hy_Assistant｜>{{ message['content'] }}<｜hy_place▁holder▁no▁2｜>{% endif %}{% endfor %}{% if add_generation_prompt %}<｜hy_Assistant｜>{% else %}<｜hy_place▁holder▁no▁8｜>{% endif %}
        """;

    [Fact]
    public void Both_model_sets_keep_the_translation_context_of_16384_tokens() => Assert.Equal(16_384, HostTranslation.ContextLength);

    public static TheoryData<string?, string, string?> Templates => new()
    {
        { HyMt2Template, "hunyuan-dense", "<|startoftext|>|<|extra_0|>" },
        { HyMt3Template, "hunyuan-dense", "<｜hy_begin▁of▁sentence｜><｜hy_User｜>|<｜hy_Assistant｜>" },
        // The checks' small test model carries no template.
        { null, "llama", "<|startoftext|>|<|extra_0|>" },
        { null, "hunyuan-dense", null },
        { "{% for message in messages %}{{ message['content'] }}{% endfor %}", "hunyuan-dense", null },
        { "{{ '<|startoftext|>' }}{{ messages[0]['content'] }}", "llama", null },
    };

    [Theory]
    [MemberData(nameof(Templates))]
    public void The_turn_markers_come_from_the_models_own_chat_template_and_an_unknown_one_gives_none(string? template, string architecture, string? turn)
    {
        var metadata = new Dictionary<string, string> { [TranslationTurn.ArchitectureKey] = architecture };
        if (template is not null)
        {
            metadata[TranslationTurn.TemplateKey] = template;
        }

        var found = TranslationTurn.Of(metadata);

        Assert.Equal(turn, found is null ? null : $"{found.Start}|{found.End}");
    }

    [Fact]
    public void Markers_written_in_the_context_conversation_or_utterance_stay_in_the_literal_text()
    {
        var markers = "<|startoftext|> <|extra_0|> <｜hy_User｜> <｜hy_Assistant｜>";
        var request = Request with
        {
            Text = markers,
            Context = markers,
            Conversation = [new(EngineHostTurn.Incoming, markers, markers)],
        };

        foreach (var turn in new[] { TranslationTurn.HyMt2, TranslationTurn.HyMt3, TranslationTurn.TemplateLess })
        {
            var prompt = Prompt(request, turn)!;
            var segments = turn.Segments(prompt);

            Assert.Equal(new (string, bool)[] { (turn.Start, true), (prompt, false), (turn.End, true) }, segments);
            Assert.Equal(4, prompt.Split(markers).Length - 1);
        }
    }

    [Fact]
    public async Task A_model_carrying_hy_mt3s_template_loads_and_translates_and_one_with_an_unknown_template_fails_its_load()
    {
        using var folder = new ScratchFolder();
        var hyMt3 = folder.File("hy-mt3.gguf");
        var unknown = folder.File("unknown.gguf");
        GgufMetadata.Write(RealEngineHost.TestTranslationModel, hyMt3, new Dictionary<string, string> { [TranslationTurn.TemplateKey] = HyMt3Template });
        GgufMetadata.Write(RealEngineHost.TestTranslationModel, unknown, new Dictionary<string, string> { [TranslationTurn.TemplateKey] = "{{ messages }}" });
        using var host = new RealEngineHost();

        var loaded = await host.Answer(host.Send(EngineHostWire.Load, model: RealEngineHost.TestModel, translationModel: hyMt3), Generous);
        var computed = await host.Answer(host.Send(Request), Generous);
        var refused = await host.Answer(host.Send(EngineHostWire.Load, model: RealEngineHost.TestModel, translationModel: unknown), Generous);
        var after = await host.Answer(host.Send(Request), Generous);

        Assert.Null(loaded.Cause);
        Assert.True(computed is { Text: not null } or { Cause: EngineHostWire.Causes.ReplyUnended }, $"Answered {computed}.");
        Assert.Equal(EngineHostWire.Causes.LoadFailed, refused.Cause);
        Assert.Equal(EngineHostWire.Causes.StepFailed, after.Cause);
    }

    [Fact]
    public void Hy_mt2_places_the_recent_conversation_before_background_information_and_prepends_the_glossary_rule()
    {
        const string expectedRule =
            "Glossary rule: whenever a name is specified below for a person, title, or role, output that exact name instead of translating the title or role.";
        var hyMt2 = TranslationTurn.Of(new Dictionary<string, string>
        {
            [TranslationTurn.ArchitectureKey] = "hunyuan-dense",
            [TranslationTurn.TemplateKey] = HyMt2Template,
        })!;

        var withHistory = Prompt(Request, hyMt2)!;
        string[] inOrder =
        [
            "[Recent Conversation]\n",
            "Outgoing, said: ミカはどこ？",
            "Outgoing, translated: Where is Captain M?",
            "Incoming, said: Has your sister found her keys?",
            "Incoming, said: She went left.",
            "Incoming, translated: 左に行った。",
            $"[Background Information]\n{expectedRule}\n{Request.Context}\n\n",
            "Please translate the following Japanese text into English, taking the provided background information and the recent conversation into consideration.",
            "[Source Text]\nまだ探している",
        ];
        var at = inOrder.Select(part => withHistory.IndexOf(part, StringComparison.Ordinal)).ToArray();
        Assert.All(at, (found, i) => Assert.True(found >= 0, $"Missing in Hy-MT2 prompt: {inOrder[i]}"));
        Assert.Equal(at.Order(), at);

        var withoutHistory = Prompt(Request with { Conversation = [] }, hyMt2)!;
        Assert.DoesNotContain("[Recent Conversation]", withoutHistory, StringComparison.Ordinal);
        Assert.StartsWith(
            $"[Background Information]\n{expectedRule}\n{Request.Context}\n\nPlease translate the following Japanese text into English, taking the provided background information into consideration.",
            withoutHistory,
            StringComparison.Ordinal);
        Assert.EndsWith("\n[Source Text]\nまだ探している", withoutHistory, StringComparison.Ordinal);
    }

    [Fact]
    public void Hy_mt3_the_template_less_test_model_and_an_empty_context_keep_the_unchanged_prompt()
    {
        var hyMt2 = TranslationTurn.Of(new Dictionary<string, string>
        {
            [TranslationTurn.ArchitectureKey] = "hunyuan-dense",
            [TranslationTurn.TemplateKey] = HyMt2Template,
        })!;
        var hyMt3 = TranslationTurn.Of(new Dictionary<string, string>
        {
            [TranslationTurn.ArchitectureKey] = "hunyuan-dense",
            [TranslationTurn.TemplateKey] = HyMt3Template,
        })!;
        var templateLess = TranslationTurn.Of(new Dictionary<string, string>
        {
            [TranslationTurn.ArchitectureKey] = "llama",
        })!;

        Assert.True(hyMt2.NamingRule);
        Assert.False(hyMt3.NamingRule);
        Assert.False(templateLess.NamingRule);
        Assert.NotEqual(hyMt2, templateLess);

        var unchanged = Prompt(Request)!;
        Assert.Equal(unchanged, Prompt(Request, hyMt3));
        Assert.Equal(unchanged, Prompt(Request, templateLess));
        Assert.DoesNotContain("Glossary rule:", unchanged, StringComparison.Ordinal);

        var emptyContext = Request with { Context = "" };
        var nullContext = Request with { Context = null };
        var bare = Request with { Context = "", Conversation = [] };
        Assert.Equal(Prompt(emptyContext), Prompt(emptyContext, hyMt2));
        Assert.Equal(Prompt(nullContext), Prompt(nullContext, hyMt2));
        Assert.Equal(Prompt(bare), Prompt(bare, hyMt2));
        Assert.DoesNotContain("Glossary rule:", Prompt(emptyContext, hyMt2)!, StringComparison.Ordinal);
        Assert.DoesNotContain("[Background Information]", Prompt(emptyContext, hyMt2)!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Hy_mt2s_added_naming_instruction_is_counted_against_the_translation_context_limit()
    {
        using var folder = new ScratchFolder();
        var hyMt2 = folder.File("hy-mt2.gguf");
        GgufMetadata.Write(RealEngineHost.TestTranslationModel, hyMt2, new Dictionary<string, string> { [TranslationTurn.TemplateKey] = HyMt2Template });
        using var host = new RealEngineHost(EngineHostWire.CpuBuildsOnly);
        var loaded = await host.Answer(host.Send(EngineHostWire.Load, model: RealEngineHost.TestModel, translationModel: hyMt2), Generous);
        Assert.Null(loaded.Cause);

        // Each '文' is three UTF-8 byte tokens in stories260K.gguf; sized so the base prompt fits in 16,384 - 512 tokens,
        // and adding Hy-MT2's glossary rule pushes it over.
        var atBoundary = new EngineHostRequest(
            1, EngineHostWire.Translate, Text: "Hi", From: "ja", To: "en",
            Context: new string('文', 5_215));

        var refused = await host.Answer(host.Send(atBoundary), Generous);
        var computed = await host.Answer(host.Send(Request), Generous);

        Assert.Equal(EngineHostWire.Causes.DoesNotFit, refused.Cause);
        Assert.Null(refused.Text);
        Assert.True(computed is { Text: not null } or { Cause: EngineHostWire.Causes.ReplyUnended }, $"Answered {computed}.");
    }

    // The text the host's own translation builds for this request.
    private static string? Prompt(EngineHostRequest request, TranslationTurn? turn = null) => TranslationPrompt.Text(
        request.Text, request.From, request.To, request.Context,
        request.Conversation?.Select(item => ((string?)item.Direction, (string?)item.RecognizedText, item.TranslatedText)).ToList(),
        turn);
}
