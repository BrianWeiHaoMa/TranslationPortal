using TranslationPortal.EngineHost;

namespace TranslationPortal.Tests.Engines;

/// <summary>The engine host's own reading of numbers in English text (T5), which needs no model (R8).</summary>
public sealed class SpokenNumbersTests
{
    [Theory]
    [InlineData("3 enemies", "three enemies")]
    [InlineData("2026", "two thousand twenty-six")]
    [InlineData("1.5", "one point five")]
    [InlineData("1,234 left", "one thousand two hundred thirty-four left")]
    [InlineData("-7 degrees", "minus seven degrees")]
    [InlineData("the 3rd and 21st and 40th", "the third and twenty-first and fortieth")]
    [InlineData("12th", "twelfth")]
    [InlineData("50% off", "fifty percent off")]
    [InlineData("0.05", "zero point zero five")]
    [InlineData("100", "one hundred")]
    [InlineData("1000000", "one million")]
    [InlineData("7,000,013", "seven million thirteen")]
    [InlineData("MP5 and B2B", "MP five and B two B")]
    [InlineData("pages 3-4", "pages three-four")]
    [InlineData("12345678901234567890", "one two three four five six seven eight nine zero one two three four five six seven eight nine zero")]
    [InlineData("No numbers here.", "No numbers here.")]
    [InlineData("A total of ３ units, set to 1.５.", "A total of three units, set to one point five.")]
    [InlineData("Set the dial to .5 or -.25.", "Set the dial to point five or minus point two five.")]
    [InlineData("It's −5 degrees.", "It's minus five degrees.")]
    [InlineData("Door code 007, room 0.", "Door code zero zero seven, room zero.")]
    [InlineData("$1.50, $0.50, $1, $1,000 and $2.5", "one dollar and fifty cents, fifty cents, one dollar, one thousand dollars and two point five dollars")]
    [InlineData("£1.01 or €3", "one pound and one penny or three euros")]
    [InlineData("¥500, ¥1 and ¥2.50", "five hundred yen, one yen and two point five zero yen")]
    [InlineData("CN¥500, CN¥1.50 and JP¥3", "five hundred yuan, one point five zero yuan and three yen")]
    [InlineData("30°C, -5°F, 1° and 90°", "thirty degrees Celsius, minus five degrees Fahrenheit, one degree and ninety degrees")]
    [InlineData("A 2.5°C rise, 1°C", "A two point five degrees Celsius rise, one degree Celsius")]
    [InlineData("Set it to 20 °C, or −¥.50", "Set it to twenty degrees Celsius, or minus point five zero yen")]
    [InlineData("40°26 and 50%3", "forty degrees twenty-six and fifty percent three")]
    [InlineData("1⁄2, 3⁄4, 2⁄3 and 5⁄8", "one half, three quarters, two thirds and five eighths")]
    [InlineData("2 1⁄2 more", "two and one half more")]
    [InlineData("1/2 HP, 24 / 7", "one slash two HP, twenty-four slash seven")]
    [InlineData("a 2× scope, 3 × 4", "a two times scope, three times four")]
    [InlineData("#1 and #22", "number one and number twenty-two")]
    [InlineData("We have >10 left.", "We have greater than ten left.")]
    [InlineData("We have <10 left.", "We have less than ten left.")]
    [InlineData("We have > 10 left.", "We have greater than ten left.")]
    [InlineData("5 < 6 and 10>5", "five less than six and ten greater than five")]
    [InlineData("≥5 and HP≤20", "greater than or equal to five and HP less than or equal to twenty")]
    [InlineData("x ≠ y and 5=5", "x does not equal y and five equals five")]
    [InlineData("10÷2 = 3+2", "ten divided by two equals three plus two")]
    [InlineData("Price ≤ $1.50", "Price less than or equal to one dollar and fifty cents")]
    [InlineData("HP≥-5%", "HP greater than or equal to minus five percent")]
    [InlineData("Over >-5 and <.5", "Over greater than minus five and less than point five")]
    [InlineData("Price 5€ or 5 €.", "Price five euros or five euros.")]
    [InlineData("Pay 1€ or 1.50€ or 500¥ or 500 CN¥.", "Pay one euro or one euro and fifty cents or five hundred yen or five hundred yuan.")]
    [InlineData("Bring 5 $20 bills.", "Bring five twenty dollars bills.")]
    [InlineData("Pay 5 ¥ .5.", "Pay five point five yen.")]
    [InlineData("We have 50 % left.", "We have fifty percent left.")]
    public void Each_number_is_read_as_english_words(string text, string spoken) =>
        Assert.Equal(spoken, SpokenNumbers.English(text));

    [Fact]
    public void No_digit_is_left_for_the_voice_to_pass_over()
    {
        var text = string.Join(' ', Enumerable.Range(0, 3_000).Select(i => $"{i * 7919L * i} {i}.{i}% {i}th -{i}"));

        Assert.DoesNotContain(SpokenNumbers.English(text), char.IsAsciiDigit);
    }
}
