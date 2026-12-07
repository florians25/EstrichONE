using EstrichOne.Api.Modules.Lexware;

namespace EstrichOne.Api.Tests.Lexware;

/// <summary>Vorschläge beim Zuordnen von Belegen: Ranking nach Bauaktennummer, Baustellenadresse, Kunde und Bauvorhaben.</summary>
public sealed class LexwareVoucherRankingTests
{
    private static readonly VoucherRankingTarget Target = new("2026-014", "Wohnanlage Lindenhof", "Musterweg 12a", "12345", "Beispielstadt",
        "Muster Bau GmbH", "lx-muster");

    private static VoucherRank Rank(string? text, string? contactId = null, string? contactName = null) =>
        LexwareVoucherRanking.Rank(Target, new VoucherRankingInput(contactId, contactName, text));

    [Fact]
    public void BauakteNumber_ScoresHighest_AndIsNamedFirst()
    {
        var rank = Rank("Angebot Estricharbeiten, Bauakte 2026-014", "lx-muster");
        rank.Suggested.ShouldBeTrue();
        rank.Reasons[0].ShouldBe(LexwareVoucherRanking.ReasonNumber);
        rank.ReasonText.ShouldBe("Nennt diese Bauakte, Kunde stimmt überein");
        // Teil einer längeren Nummer zählt nicht.
        Rank("Bauakte 2026-0140").Reasons.ShouldNotContain(LexwareVoucherRanking.ReasonNumber);
    }

    [Fact]
    public void SiteAddress_WithHouseNumber_IsSuggested_EvenForOtherContacts()
    {
        var rank = Rank("Bauvorhaben: Musterweg 12 a, 12345 Beispielstadt", "lx-andere", "Bautraeger Beispiel AG");
        rank.Suggested.ShouldBeTrue();
        rank.Reasons.ShouldBe([LexwareVoucherRanking.ReasonAddress, LexwareVoucherRanking.ReasonPlace]);
        rank.ReasonText.ShouldBe("Adresse stimmt überein, PLZ und Ort stimmen überein");
    }

    [Fact]
    public void Street_IsNormalized_StrasseAndAbbreviation()
    {
        var target = Target with { Street = "Hauptstraße 5" };
        LexwareVoucherRanking.Rank(target, new VoucherRankingInput(null, null, "Leistungsort Hauptstr. 5, 12345 Beispielstadt")).Reasons[0]
            .ShouldBe(LexwareVoucherRanking.ReasonAddress);
        LexwareVoucherRanking.Rank(target, new VoucherRankingInput(null, null, "HAUPTSTRASSE 5")).Reasons[0].ShouldBe(LexwareVoucherRanking.ReasonAddress);
        // Andere Hausnummer: nur die Straße, allein kein Vorschlag.
        var other = LexwareVoucherRanking.Rank(target, new VoucherRankingInput(null, null, "Hauptstraße 50"));
        other.Reasons.ShouldBe([LexwareVoucherRanking.ReasonStreet]);
        other.Suggested.ShouldBeFalse();
    }

    [Fact]
    public void CustomerAlone_IsNoSuggestion_ButCustomerAndPlace_Is()
    {
        var customerOnly = Rank("Reparatur Garage", "lx-muster");
        customerOnly.Score.ShouldBe(20);
        customerOnly.Suggested.ShouldBeFalse();
        customerOnly.ReasonText.ShouldBeNull();

        var withPlace = Rank("Lieferung nach 12345 Beispielstadt", "lx-muster");
        withPlace.Suggested.ShouldBeTrue();
        withPlace.ReasonText.ShouldBe("Kunde stimmt überein, PLZ und Ort stimmen überein");
    }

    [Fact]
    public void CustomerName_WithoutLegalForm_MatchesUnlinkedContact()
    {
        LexwareVoucherRanking.SameName("Muster Bau GmbH", "MUSTER BAU GMBH & Co. KG").ShouldBeTrue();
        LexwareVoucherRanking.SameName("Muster Bau GmbH", "Beispiel Haus GmbH").ShouldBeFalse();
        LexwareVoucherRanking.SameName("AB", "AB GmbH").ShouldBeFalse();
        var rank = Rank("Wohnanlage Lindenhof, Estrich EG", null, "MUSTER BAU GMBH & Co. KG");
        rank.Reasons.ShouldBe([LexwareVoucherRanking.ReasonCustomerName, LexwareVoucherRanking.ReasonTitle]);
        rank.Suggested.ShouldBeTrue();
    }

    [Fact]
    public void Title_NeedsAllSignificantWords()
    {
        Rank("Lindenhof").Reasons.ShouldNotContain(LexwareVoucherRanking.ReasonTitle);
        Rank("Wohnanlage Lindenhof").Reasons.ShouldContain(LexwareVoucherRanking.ReasonTitle);
        // Ohne Text (Beleg nicht einzeln gelesen) zählt nur der Kontakt.
        Rank(null, "lx-muster").Reasons.ShouldBe([LexwareVoucherRanking.ReasonContact]);
    }
}
