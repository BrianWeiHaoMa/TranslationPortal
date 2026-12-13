namespace TranslationPortal.Engines;

/// <summary>One stock voice of the voice model (N2): the publisher's name, its language, and its file's SHA-256.</summary>
internal sealed record LocalVoice(string Name, Language Language, string Sha256)
{
    /// <summary>Its file's name, in the manifest and in the publisher's repository.</summary>
    internal string FileName => $"{Name}.bin";
}

/// <summary>Where the voice model is stored, if the manifest names one, and each voice's file, by the voice's name.</summary>
internal sealed record LocalVoiceFiles(string? Model, IReadOnlyDictionary<string, string> Voices);

/// <summary>
/// The local engine's voices (P3): Kokoro-82M v1.0's 28 English, 5 Japanese, 8 Mandarin and 3 Spanish voices by the names
/// its publisher gives them, each keyed to its file in the manifest, and one default per language.
/// </summary>
internal static class LocalVoices
{
    /// <summary>The size every voice file has: 510 style vectors of 256 floats.</summary>
    internal const long FileSize = 522_240;

    // The hashes are those the publisher's repository states for each file at the manifest's commit.
    internal static readonly IReadOnlyList<LocalVoice> All =
    [
        new("af_heart", Language.English, "d583ccff3cdca2f7fae535cb998ac07e9fcb90f09737b9a41fa2734ec44a8f0b"),
        new("af_alloy", Language.English, "c4a6b876047fd7fb472edf4ebd63cfac7c3b958a7cae7c106e8f038ca6308c45"),
        new("af_aoede", Language.English, "4a004c33430762e2461eedb2013fad808ef4ab3121f5300f554476caf58d8361"),
        new("af_bella", Language.English, "f69d836209b78eb8c66e75e3cda491e26ea838a3674257e9d4e5703cbaf55c8b"),
        new("af_jessica", Language.English, "a240a5e3c15b43563d6e923bdca8ef5613a23471d9b77653694012435df23bd8"),
        new("af_kore", Language.English, "9be5221b6a941c04b561959b8ff0b06e809444dcc4ab7e75a7b23606f691819e"),
        new("af_nicole", Language.English, "cd2191ab31b914ed7b318416b0e4440fdf392ddad9106a060819aa600a64f59a"),
        new("af_nova", Language.English, "18778272caa0d0eebaea251c35fd635f038434f9eee5e691d02a174bd328414f"),
        new("af_river", Language.English, "00a2bcf82b1d86e8f19902ede58c65ccf6c0e43b44b7d74fad54e5d8933c9c30"),
        new("af_sarah", Language.English, "4409fbc125afabacc615d94db5398d847006a737b0247d6892b7a9a0007a2f0a"),
        new("af_sky", Language.English, "4435255c9744f3f31659e0d714ab7689bf65d9e77ec1cce060f083912614f0b9"),
        new("am_adam", Language.English, "162b035ed91cfc48b6046982184c645f72edcdd1b82843347f605d7bf7b15716"),
        new("am_echo", Language.English, "3968b92c3c4cd1c4416dbded36c13eaa388a90d5788d02a13e4d781f5f8cf3c3"),
        new("am_eric", Language.English, "e8b5be17edd1e3636901ce7598baafe2dc8dd8ff707a0c23bf9e461add7e2832"),
        new("am_fenrir", Language.English, "c27989f741f7ee34d273a39d8a595cc0837d35f5ced9a29b7cc162614616df43"),
        new("am_liam", Language.English, "52403be32fd047c6a44517cb0bcd6b134f2a18baa73e70ef41651e0eab921ade"),
        new("am_michael", Language.English, "1d1f21dd8da39c30705cd4c75d039d265e9bc4a2a93ed09bc9e1b1225eb95ba1"),
        new("am_onyx", Language.English, "da5d135b424164916d75a68ffb4c2abce3d7d5ccc82dd1ee6cf447ce286145e6"),
        new("am_puck", Language.English, "fcf73c989033e9233e0b98713eca600c8c74dcc1614b37009d5450ff4a2274a0"),
        new("am_santa", Language.English, "61150cf726ab6c5ed7a99f90a304f91f5a72c00c592e89ec94e5df11c319227a"),
        new("bf_alice", Language.English, "08afa6ba24da61ea5e8efa139e5aadc938d83f0a6da5a900adaf763ac1da5573"),
        new("bf_emma", Language.English, "669fe0647f9dd04fcab92f1439a40eeb4c8b4ab1f82e4996fe3d918ce4a63b73"),
        new("bf_isabella", Language.English, "3754352c4aaa46d17f27654ab7518d65b62ad6163a0f55a5f4330c2da2c4e94f"),
        new("bf_lily", Language.English, "5e0ee32ebe64a467124976b14e69590746f1c4ce41a12b587a50c862edfea335"),
        new("bm_daniel", Language.English, "6b3194bbceffb746733cbc22c8f593dd44e401a71d53895a2dca891bc595a1e8"),
        new("bm_fable", Language.English, "f889083196807b4adb15e9204252165f503b8d33d3982e681c52443c49d798f1"),
        new("bm_george", Language.English, "c4b235a4c1f2cd3b939fed08b899ce9385638b763f7b73a59616c4fc9bd6c9bc"),
        new("bm_lewis", Language.English, "b8f671cef828c30e66fdf0b0756a76bba58f6bb3398cbbf27058642acbcedb97"),
        new("jf_alpha", Language.Japanese, "56b479360aad9f367aeb8cef908f9201cf48b4555e488c5f4590c9dfcd978bb6"),
        new("jf_gongitsune", Language.Japanese, "0f1181f3772d27b7c12aaf4bcd71e31b186c4146e330d074a3dc64ee392af396"),
        new("jf_nezumi", Language.Japanese, "13cb71eebb0b48739d444558322aa35a8c9a489b80e1e631f14d2e6aea93026b"),
        new("jf_tebukuro", Language.Japanese, "29c6c0561b4288d59639677bebe7533c919743d5ea68d0d2ae992644beea6696"),
        new("jm_kumo", Language.Japanese, "09e959d239724c734d65661f06f14cdabcddfd476bfaaad905a937099ae9e64f"),
        new("zf_xiaobei", Language.MandarinChinese, "5dde6e1c9c4f12c8b327bc29c0cee361a23b52b952c04636858ba637ec66e640"),
        new("zf_xiaoni", Language.MandarinChinese, "08892b62a39af0a615cd0581238db7e19e44c578e8fa0bfd0e586e93327d9cba"),
        new("zf_xiaoxiao", Language.MandarinChinese, "03adb5d5e3ddd88b047954e974e651cb0a4b524c985057e5d872e962c7be1169"),
        new("zf_xiaoyi", Language.MandarinChinese, "bc1555c5c486099196ac254bae5e0bb543c121952a3092f50b7d8724f1bc36b3"),
        new("zm_yunjian", Language.MandarinChinese, "de48a00bdbf3649f07162269a2b6e0513604389bfac8a2e6c75cb34b323ad6fa"),
        new("zm_yunxi", Language.MandarinChinese, "7243892fb4e560d47014090ddf010f8b8b790f3c6b029ff82b2ac06aa4e27c8b"),
        new("zm_yunxia", Language.MandarinChinese, "6b2b8fc15b3df19a368daebe5c581c7fabf433ee5b8a17ffd6b3d723cff8936d"),
        new("zm_yunyang", Language.MandarinChinese, "261e2c89470534dbbcb8fd98b8fdc495ec94063d9bb6c8277f7be43cccba3f42"),
        new("ef_dora", Language.Spanish, "f66ec66bd295acb18372e37008533a9a3228483ccd294e7538d5d9294ac9a532"),
        new("em_alex", Language.Spanish, "27809e9eafdcbcfff90a3016c697568676531de2a2c39cee29c96c7bd6b83e95"),
        new("em_santa", Language.Spanish, "ad43b774e1ca24d05c6161297d8aeb770ac3d29bb95daf516727af5f7d543683"),
    ];

    /// <summary>The voices of <paramref name="language"/>, by name, in the catalogue's order; none for a language not offered.</summary>
    internal static IReadOnlyList<string> Of(Language language) =>
        All.Where(voice => voice.Language == language).Select(voice => voice.Name).ToList();

    /// <summary>
    /// How the window shows a voice of the catalogue: the publisher's name after its prefix, capitalized (<c>af_heart</c>
    /// is <c>Heart</c>), over the voice's gender, after its accent for English, where the prefix's first letter names
    /// it (<c>a</c> American, <c>b</c> British); null for a name the catalogue does not list. The publisher's name stays
    /// the voice's name everywhere else: at the Engines boundary, in the saved settings, and in export files.
    /// </summary>
    internal static (string Name, string Detail)? Describe(string voice)
    {
        if (All.FirstOrDefault(listed => listed.Name == voice) is not { } listed || voice.IndexOf('_', StringComparison.Ordinal) != 2)
        {
            return null;
        }

        var name = char.ToUpperInvariant(voice[3]) + voice[4..];
        var gender = voice[1] == 'm' ? "male" : "female";
        return listed.Language == Language.English
            ? (name, (voice[0] == 'b' ? "British" : "American") + " · " + gender)
            : (name, gender);
    }

    /// <summary>
    /// The voice used for <paramref name="language"/> until the user chooses one: the publisher's best-graded English voice
    /// (`VOICES.md`), and the first listed Japanese, Mandarin and Spanish ones.
    /// </summary>
    internal static string DefaultOf(Language language) => language switch
    {
        Language.English => "af_heart",
        Language.Japanese => "jf_alpha",
        Language.MandarinChinese => "zf_xiaobei",
        Language.Spanish => "ef_dora",
        _ => throw new ArgumentOutOfRangeException(nameof(language)),
    };
}
