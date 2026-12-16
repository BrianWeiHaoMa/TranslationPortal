using TranslationPortal.EngineHost;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The local voice's Spanish front end, which needs no model (R8): what the transcript shows is exactly what is voiced
/// (G18), whole (G7), so a number, a negation, a stress or a name is said and never dropped, and text it cannot say is
/// refused rather than voiced in part.
/// </summary>
public sealed class SpanishFrontEndTests
{
    private static readonly FrontEnds FrontEnds = FrontEnds.Load();

    [Fact]
    public void A_stress_minimal_pair_is_said_with_its_own_stress()
    {
        var doctor = Spanish("médico");
        var treated = Spanish("medicó");

        Assert.NotEqual(doctor, treated);
        Assert.StartsWith("mˈe", doctor, StringComparison.Ordinal);
        Assert.EndsWith("kˈo", treated, StringComparison.Ordinal);
    }

    [Fact]
    public void Numbers_and_a_negation_are_each_said_as_their_own_words()
    {
        var said = Spanish("Quedan 15, no 50");

        Assert.Contains(Spanish("quince"), said, StringComparison.Ordinal);
        Assert.Contains(Spanish("cincuenta"), said, StringComparison.Ordinal);
        // The library alone reads "no" as its abbreviation for "número".
        Assert.Contains(" nˈo ", said, StringComparison.Ordinal);
        Assert.DoesNotContain(Spanish("número"), said, StringComparison.Ordinal);
        Assert.Contains(",", said, StringComparison.Ordinal);
        Assert.Equal("nˈo.", Spanish("No."));
        // A negation before a number, after its period, stays a negation; the written abbreviations stay "número".
        Assert.Equal(Spanish("No, cincuenta son demasiados.").Replace(",", "", StringComparison.Ordinal), Spanish("No. 50 son demasiados."));
        Assert.Contains(Spanish("número"), Spanish("n.º 5"), StringComparison.Ordinal);
        Assert.Contains(Spanish("número"), Spanish("núm. 5"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("12/12/2026", "doce de diciembre de dos mil veintiséis")]
    [InlineData("3:15", "tres y quince")]
    [InlineData("-5", "menos cinco")]
    [InlineData("20°", "veinte grados")]
    [InlineData("1.º", "primero")]
    [InlineData("3ª", "tercera")]
    [InlineData("10 h", "diez horas")]
    [InlineData("la h", "la hache")]
    [InlineData("3,5", "tres coma cinco")]
    [InlineData("Cuesta ¥500", "Cuesta 500 yenes")]
    [InlineData("Cuesta ￥1", "Cuesta 1 yen")]
    [InlineData("Son 20 CN¥", "Son 20 yuanes")]
    [InlineData("£5", "5 libras")]
    [InlineData("Son cn¥100.", "Son 100 yuanes.")]
    [InlineData("La holgura es 0.001 mm.", "La holgura es 0,001 mm.")]
    [InlineData("Es 1/2 litro.", "Es 1 barra 2 litro.")]
    [InlineData("Corre a 30 km/h.", "Corre a treinta kilómetros por hora.")]
    [InlineData("Mide 25 m².", "Mide veinticinco metros cuadrados.")]
    [InlineData("A las 10h30.", "A las diez y treinta.")]
    [InlineData("La clave es 0042.", "La clave es cero cero cuatro dos.")]
    [InlineData("Temperatura: −5 °C.", "Temperatura: menos cinco grados Celsius.")]
    [InlineData("Tarda 5 μs.", "Tarda cinco microsegundos.")]
    [InlineData("Un archivo MP3 en 3D con 5G.", "Un archivo MP tres en tres D con cinco G.")]
    [InlineData("El 01/02/2026 a las 3:05.", "El primero de febrero de dos mil veintiséis a las tres y cinco.")]
    [InlineData("2🏆1", "2 1")]
    [InlineData("Go🔥now", "Go now")]
    [InlineData("Me quedan 2❤️3⭐", "Me quedan 2 3")]
    [InlineData("5 < 6", "5 menor que 6")]
    [InlineData("Tenemos >10.", "Tenemos mayor que 10.")]
    [InlineData("Tenemos <10.", "Tenemos menor que 10.")]
    [InlineData("Precio 5€.", "Precio 5 euros.")]
    [InlineData("Precio 5 €.", "Precio 5 euros.")]
    [InlineData("Precio 5$.", "Precio 5 dólares.")]
    [InlineData("Precio 5 $.", "Precio 5 dólares.")]
    [InlineData("Tenemos >$5.", "Tenemos mayor que 5 dólares.")]
    [InlineData("Tenemos >5€.", "Tenemos mayor que 5 euros.")]
    [InlineData("Tenemos >£5.", "Tenemos mayor que 5 libras.")]
    [InlineData("Saldo <-€5.", "Saldo menor que menos 5 euros.")]
    [InlineData("Saldo <-€ 5.", "Saldo menor que menos 5 euros.")]
    [InlineData("La tasa es <.5.", "La tasa es menor que 0,5.")]
    [InlineData("Saldo <½.", "Saldo menor que 1 barra 2.")]
    [InlineData("Saldo <1½.", "Saldo menor que 1 y 1 barra 2.")]
    [InlineData("Hay 5 CN¥20 billetes.", "Hay 5 20 yuanes billetes.")]
    [InlineData("Hay 5 ¥ 20 billetes.", "Hay 5 20 yenes billetes.")]
    [InlineData("Hay 5 ¥.5 billetes.", "Hay 5 0,5 yenes billetes.")]
    [InlineData("Queda 50 %.", "Queda 50%.")]
    [InlineData("Queda 50  %.", "Queda 50%.")]
    public void A_date_a_time_and_other_numbers_are_read_as_words(string written, string words) =>
        Assert.Equal(Spanish(words), Spanish(written));

    [Fact]
    public void Inverted_marks_go_unsaid_and_the_sentence_and_a_name_in_it_are_said()
    {
        Assert.Equal("sˈi?", Spanish("¿Sí?"));
        var said = Spanish("¿Dónde está Wraith?");

        Assert.EndsWith("?", said, StringComparison.Ordinal);
        Assert.Contains("wɾˈajt", said, StringComparison.Ordinal);
        Assert.True(FrontEnds.CanSay("¡Hola, amigo! ¿Dónde está Wraith?", "es"));
        Assert.Equal("ˈola, amˈiɣo!", Spanish("¡Hola, amigo!"));
    }

    [Fact]
    public void An_abbreviation_keeps_its_period_for_the_library_and_a_period_before_a_capital_ends_a_sentence()
    {
        Assert.Equal(Spanish("El señor López llegó."), Spanish("El Sr. López llegó."));
        Assert.Contains(Spanish("estados unidos"), Spanish("Vive en EE. UU. desde 2020."), StringComparison.Ordinal);
        Assert.Contains(Spanish("ocho a eme"), Spanish("Salgo a las 8 a. m. mañana."), StringComparison.Ordinal);
        Assert.Contains(Spanish("por ejemplo"), Spanish("Algo, p. ej. un libro."), StringComparison.Ordinal);
        Assert.Equal(Spanish("Esto es la clase A.") + " " + Spanish("Luego seguimos."), Spanish("Esto es la clase A. Luego seguimos."));
    }

    [Fact]
    public void A_text_needing_several_passes_is_said_to_its_last_word()
    {
        var text = string.Concat(Enumerable.Repeat("Vamos a la casa de la izquierda, que está vacía. ", 25)) + "Último.";
        var said = Spanish(text);

        var passes = KokoroPhonemes.Passes(said);
        Assert.True(passes.Count >= 3, $"{passes.Count} passes");
        Assert.EndsWith(Spanish("Último."), said, StringComparison.Ordinal);
        Assert.Equal(KokoroPhonemes.Passes(Spanish("Último."))[0], passes[^1][^KokoroPhonemes.Passes(Spanish("Último."))[0].Length..]);
    }

    [Theory]
    [InlineData("Hola 漢字")]
    [InlineData("Hola 𠮷")]
    [InlineData("Tengo 𐒠")]
    [InlineData("Привет, amigo")]
    [InlineData("안녕 amigo")]
    [InlineData("Cuesta 5 ₹")]
    [InlineData("Tengo $.")]
    [InlineData("Hola <tag>")]
    [InlineData("a < b")]
    [InlineData("10 >")]
    [InlineData("<10>")]
    [InlineData("99999999999999999999 personas")]
    [InlineData("El 11.º")]
    [InlineData("Straße")]
    public void Text_with_a_word_it_cannot_say_is_refused_rather_than_said_in_part(string text)
    {
        Assert.Null(FrontEnds.Phonemes(text, "es", "ef_dora"));
        Assert.False(FrontEnds.CanSay(text, "es"));
    }

    [Theory]
    [InlineData("ef_dora")]
    [InlineData("em_alex")]
    [InlineData("em_santa")]
    public void Only_a_spanish_voice_speaks_it(string voice)
    {
        Assert.NotNull(FrontEnds.Phonemes("Hola, amigo.", "es", voice));
        Assert.Null(FrontEnds.Phonemes("Hola, amigo.", "es", "af_heart"));
        Assert.Null(FrontEnds.Phonemes("Hola, amigo.", "es", "jf_alpha"));
        Assert.Null(FrontEnds.Phonemes("Hola, amigo.", "en", voice));
    }

    [Fact]
    public void Another_latin_letter_is_said_without_its_accent_and_every_sound_is_in_the_alphabet()
    {
        Assert.Equal(Spanish("Francois"), Spanish("François"));
        Assert.NotEmpty(KokoroPhonemes.Passes(Spanish("Ñandú, cigüeña, chico, llave, perro, guerra, Ximena y zapato.")));
        Assert.Contains("ʧ", Spanish("chico"), StringComparison.Ordinal);
    }

    [Fact]
    public void Emoji_and_comparison_signs_keep_adjacent_numbers_and_directions_distinct()
    {
        Assert.NotEqual(Spanish("21"), Spanish("2🏆1"));
        Assert.NotEqual(Spanish("Tenemos <10."), Spanish("Tenemos >10."));
        Assert.NotEqual(Spanish("Precio 5."), Spanish("Precio 5€."));
        Assert.NotEqual(Spanish("Queda 50."), Spanish("Queda 50 %."));
        Assert.Contains(Spanish("dos"), Spanish("Me quedan 2❤️3⭐"), StringComparison.Ordinal);
        Assert.Contains(Spanish("tres"), Spanish("Me quedan 2❤️3⭐"), StringComparison.Ordinal);
    }

    private static string Spanish(string text) =>
        FrontEnds.Phonemes(text, "es", "ef_dora") ?? throw new Xunit.Sdk.XunitException($"\"{text}\" was not said.");
}
