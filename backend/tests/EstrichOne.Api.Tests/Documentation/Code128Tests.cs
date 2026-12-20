using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Tests.Support;

namespace EstrichOne.Api.Tests.Documentation;

/// <summary>Strichcode Code 128 (Zeichensätze B und C): Mustertabelle, Prüfzeichen, Wahl des Zeichensatzes und Rücklesen.</summary>
public sealed class Code128Tests
{
    [Fact]
    public void PatternTable_HasAll107Symbols_EachElevenModulesWide_WithEvenBarsAndNoDuplicates()
    {
        Code128.Patterns.Length.ShouldBe(107);
        Code128.Patterns.Distinct().Count().ShouldBe(107);
        for (var i = 0; i < 106; i++)
        {
            var widths = Code128.Patterns[i].Select(c => c - '0').ToList();
            widths.Count.ShouldBe(6);
            widths.Sum().ShouldBe(11, $"Zeichen {i}");
            // Striche (1., 3., 5. Element) ergeben in Code 128 immer eine gerade Modulzahl.
            (widths[0] + widths[2] + widths[4]).ShouldBe((widths[0] + widths[2] + widths[4]) / 2 * 2, $"Zeichen {i}");
        }

        Code128.Patterns[Code128.Stop].Select(c => c - '0').Sum().ShouldBe(13);
        // Bekannte Referenzmuster: Start B, Start C, Stopp und Zeichen 0 („Leerzeichen“ bzw. „00“).
        Code128.Patterns[Code128.StartB].ShouldBe("211214");
        Code128.Patterns[Code128.StartC].ShouldBe("211232");
        Code128.Patterns[Code128.Stop].ShouldBe("2331112");
        Code128.Patterns[0].ShouldBe("212222");
    }

    [Theory]
    // Start B: 104 + 48 + 2 x 42 + 3 x 42 + 4 x 17 + 5 x 18 + 6 x 19 + 7 x 35 = 879, Prüfzeichen 879 mod 103 = 55.
    [InlineData("PJJ123C", new[] { 104, 48, 42, 42, 17, 18, 19, 35, 55, 106 })]
    // Bauvorhaben-Nr.: Ziffernpaare in C, Bindestrich und ungerader Rest in B.
    [InlineData("2026-041", new[] { 105, 20, 26, 100, 13, 16, 20, 17, 24, 106 })]
    // Bestell-Nr.: Wechsel nach C nur, wenn er Zeichen spart („0001“ ja, „2026“ zwischen zwei Bindestrichen nicht).
    [InlineData("B-2026-0001", new[] { 104, 34, 13, 18, 16, 18, 22, 13, 99, 0, 1, 58, 106 })]
    [InlineData("12345678", new[] { 105, 12, 34, 56, 78, 47, 106 })]
    [InlineData("A", new[] { 104, 33, 34, 106 })]
    public void Symbols_ChooseTheShortestSubsetSequence_AndTheCorrectCheckDigit(string value, int[] expected) =>
        Code128.Symbols(value).ShouldBe(expected);

    [Fact]
    public void Widths_ForAProjectNumber_Are112Modules_AndReadBack()
    {
        var widths = Code128.Widths("2026-041");
        widths.Sum().ShouldBe(112);
        widths[0].ShouldBe(2);
        widths.Count.ShouldBe((9 * 6) + 7);
        BarcodeReader.Decode(widths).ShouldBe("2026-041");
        // Gesamtbreite mit Ruhezonen bei 0,375 mm Modulbreite: (112 + 20) x 0,375 = 49,5 mm.
        PdfBarcode.Width("2026-041")!.Value.ShouldBe(49.5, 0.01);
        // Bei wenig Platz schmaler, aber nie unter 0,33 mm Modulbreite; sonst kein Code.
        PdfBarcode.Fit("2026-041", 45)!.Value.ShouldBeGreaterThanOrEqualTo(PdfBarcode.MinModule);
        PdfBarcode.Fit("2026-041", 43).ShouldBeNull();
    }

    [Theory]
    [InlineData("2026-014")]
    [InlineData("BV 2026/7")]
    [InlineData("0000000000001")]
    [InlineData("a1b22c333d4444")]
    [InlineData(" ~!")]
    public void Encoded_Values_DecodeToTheSameText(string value) =>
        BarcodeReader.Decode(Code128.Widths(value)).ShouldBe(value);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Straße")]
    [InlineData("2026\t041")]
    public void Values_OutsidePrintableAscii_AreNotEncoded(string? value)
    {
        Code128.CanEncode(value).ShouldBeFalse();
        PdfBarcode.Width(value).ShouldBeNull();
    }
}
