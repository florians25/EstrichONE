import SwiftUI

/// Liste im Aussehen von EstrichONE. Ersetzt in der App die Systemliste: Jeder Abschnitt ist eine Karte mit feinem Rand und kleinen
/// Ecken, die Überschrift steht grau darüber. Die Systemliste rundet ihre Abschnitte sehr stark und lässt das nicht ändern, deshalb
/// zeichnet die App die Karten selbst. Wischen, Antippen und Aktualisieren bleiben die des Systems.
/// `system`: unveränderte Systemliste, zum Beispiel zum Umsortieren.
struct List<Content: View>: View {
    private let system: Bool
    private let content: Content

    init(system: Bool = false, @ViewBuilder content: () -> Content) {
        self.system = system
        self.content = content()
    }

    var body: some View {
        if #available(iOS 18.0, *), !system {
            CardList(content: content)
        } else {
            SystemList(content: content)
        }
    }
}

/// Formular: gleiche Karten wie `List`, Eingabefelder (`FieldBox`) stehen frei mit der Beschriftung darüber.
struct Form<Content: View>: View {
    private let system: Bool
    private let content: Content

    init(system: Bool = false, @ViewBuilder content: () -> Content) {
        self.system = system
        self.content = content()
    }

    var body: some View {
        List(system: system) { content }
    }
}

/// Formular mit denselben Karten, aber ohne Systemliste. Für lange Formulare mit Feldern, die je nach Angabe erscheinen: Die Systemliste
/// behielt dort beim Springen alte Zeilenhöhen, dann lagen Felder übereinander. Hier steht jede Zeile fest unter der anderen.
struct StackForm<Content: View>: View {
    private let content: Content

    init(@ViewBuilder content: () -> Content) { self.content = content() }

    var body: some View {
        if #available(iOS 18.0, *) {
            ScrollView {
                CardColumn(side: pageMargin) { content }
                    .padding(.top, Space.m)
                    .padding(.bottom, Space.l)
            }
            .background(Theme.canvas)
        } else {
            SystemList(content: content)
        }
    }
}

/// Sehr langes `StackForm` aus mehreren Teilen (`StackPart`). Jeder Teil ordnet nur seine eigenen Abschnitte; ändert sich ein Feld,
/// wird nicht die ganze Seite neu aufgebaut.
struct StackPages<Content: View>: View {
    private let content: Content

    init(@ViewBuilder content: () -> Content) { self.content = content() }

    var body: some View {
        if #available(iOS 18.0, *) {
            ScrollView {
                VStack(alignment: .leading, spacing: Space.l + 2) { content }
                    .padding(.top, Space.m)
                    .padding(.bottom, Space.l)
            }
            .background(Theme.canvas)
        } else {
            SystemList(content: content)
        }
    }
}

/// Teil von `StackPages` mit eigenen Abschnitten.
struct StackPart<Content: View>: View {
    private let content: Content

    init(@ViewBuilder content: () -> Content) { self.content = content() }

    var body: some View {
        if #available(iOS 18.0, *) {
            CardColumn(side: pageMargin) { content }
        } else {
            content
        }
    }
}

/// Abschnitt wie im System. Der Fußtext ist zusätzlich gekennzeichnet: Je nach Aufbau zählt ihn das System zu den Zeilen, dann stünde
/// er als eigene Zeile in der Karte statt klein und grau darunter.
struct Section<Header: View, Content: View, Footer: View>: View {
    private let content: Content
    private let header: Header
    private let footer: Footer

    init(@ViewBuilder content: () -> Content, @ViewBuilder header: () -> Header, @ViewBuilder footer: () -> Footer) {
        self.content = content()
        self.header = header()
        self.footer = footer()
    }

    var body: some View {
        SwiftUI.Section {
            content
        } header: {
            header
        } footer: {
            footer.modifier(FooterRow())
        }
    }
}

extension Section where Footer == EmptyView {
    init(@ViewBuilder content: () -> Content, @ViewBuilder header: () -> Header) {
        self.init(content: content, header: header, footer: { EmptyView() })
    }
}

extension Section where Header == EmptyView {
    init(@ViewBuilder content: () -> Content, @ViewBuilder footer: () -> Footer) {
        self.init(content: content, header: { EmptyView() }, footer: footer)
    }
}

extension Section where Header == EmptyView, Footer == EmptyView {
    init(@ViewBuilder content: () -> Content) {
        self.init(content: content, header: { EmptyView() }, footer: { EmptyView() })
    }
}

extension Section where Header == Text, Footer == EmptyView {
    init(_ title: String, @ViewBuilder content: () -> Content) {
        self.init(content: content, header: { Text(title) }, footer: { EmptyView() })
    }
}

private struct FooterRow: ViewModifier {
    func body(content: Content) -> some View {
        if #available(iOS 18.0, *) { content.containerValue(\.rowIsFooter, true) } else { content }
    }
}

private struct SystemList<Content: View>: View {
    @Environment(\.colorScheme) private var scheme
    let content: Content

    var body: some View {
        SwiftUI.List {
            // Im Dunkelmodus wären die Karten sonst grau statt dunkelblau.
            content.listRowBackground(scheme == .dark ? Theme.surface : nil)
        }
        .scrollContentBackground(.hidden)
        .background(Theme.canvas)
        .environment(\.isSystemList, true)
    }
}

private extension EnvironmentValues {
    /// Nur in der Systemliste gelten Abstand und Hintergrund der Zeile selbst. In den eigenen Karten setzt sie `PlacedRow`; eine
    /// Angabe an der Zeile ginge dort vor und nähme ihr den Seitenrand.
    @Entry var isSystemList = false
}

// MARK: Angaben einer Zeile

/// Farbe einer Zeile, wenn sie nicht weiß ist.
struct RowFill: Equatable, Sendable {
    var color: Color
    var border: Color?
    /// Ausgewählte Zeile: hellblauer Streifen am linken Rand.
    var isSelected = false
}

@available(iOS 18.0, *)
extension ContainerValues {
    /// Steht ohne Karte auf dem Hintergrund (Kacheln, Eingabefelder, Hinweise).
    @Entry var rowIsFree: Bool = false
    /// Fußtext eines Abschnitts (`Section`).
    @Entry var rowIsFooter: Bool = false
    @Entry var rowInsets: EdgeInsets?
    @Entry var rowFill: RowFill?
    @Entry var rowLink: RowLink = .line
}

/// Übergang zur Zeile darüber: feine Linie, ohne Linie oder eine neue Karte.
enum RowLink: Sendable { case line, joined, newCard }

private struct LinkedRow: ViewModifier {
    let link: RowLink

    func body(content: Content) -> some View {
        if #available(iOS 18.0, *) { content.containerValue(\.rowLink, link) } else { content }
    }
}

private struct FreeRow: ViewModifier {
    func body(content: Content) -> some View {
        let row = content.modifier(SystemRow { AnyView($0.listRowBackground(Color.clear).listRowSeparator(.hidden)) })
        if #available(iOS 18.0, *) { row.containerValue(\.rowIsFree, true) } else { row }
    }
}

/// Wendet Angaben nur an, wenn die Zeile in einer Systemliste steht.
private struct SystemRow: ViewModifier {
    let apply: (Content) -> AnyView
    @Environment(\.isSystemList) private var isSystemList

    func body(content: Content) -> some View {
        if isSystemList { apply(content) } else { content }
    }
}

private struct FilledRow: ViewModifier {
    let fill: RowFill?

    func body(content: Content) -> some View {
        let row = content.modifier(SystemRow { [fill] in AnyView($0.listRowBackground(fill?.color)) })
        if #available(iOS 18.0, *) { row.containerValue(\.rowFill, fill) } else { row }
    }
}

private struct InsetRow: ViewModifier {
    let insets: EdgeInsets

    func body(content: Content) -> some View {
        let row = content.modifier(SystemRow { [insets] in AnyView($0.listRowInsets(insets)) })
        if #available(iOS 18.0, *) { row.containerValue(\.rowInsets, insets) } else { row }
    }
}

extension View {
    /// Zeile ohne Karte, direkt auf dem Hintergrund.
    func freeRow() -> some View { modifier(FreeRow()) }

    /// Übergang zur Zeile darüber (Vorgabe: feine Linie).
    func rowLink(_ link: RowLink) -> some View { modifier(LinkedRow(link: link)) }

    /// Farbige Zeile; `border` färbt den Rand der Karte.
    func rowFill(_ color: Color, border: Color? = nil) -> some View {
        modifier(FilledRow(fill: RowFill(color: color, border: border)))
    }

    /// Ausgewählte Zeile: zart blau hinterlegt mit hellblauem Streifen links.
    func selectedRow(_ isSelected: Bool) -> some View {
        modifier(FilledRow(fill: isSelected ? RowFill(color: Theme.accentSoft, isSelected: true) : nil))
    }

    /// Abstand des Inhalts zum Rand der Karte (bei freien Zeilen zum Seitenrand).
    func rowInsets(_ insets: EdgeInsets) -> some View { modifier(InsetRow(insets: insets)) }
}

// MARK: Karten

/// Rand der Seite, in dem die Karten stehen.
private let pageMargin: CGFloat = 16

@available(iOS 18.0, *)
private struct CardList<Content: View>: View {
    let content: Content

    var body: some View {
        SwiftUI.List {
            Group(sections: content) { sections in
                ForEach(sections) { section in
                    CardSection(section: section, isFirst: section.id == sections.first?.id, side: pageMargin)
                }
            }
            Color.clear.frame(height: Space.l)
                .listRowInsets(EdgeInsets())
                .listRowBackground(Color.clear)
                .listRowSeparator(.hidden)
                .accessibilityHidden(true)
        }
        .listStyle(.plain)
        .environment(\.defaultMinListRowHeight, 0)
        .scrollContentBackground(.hidden)
        .background(Theme.canvas)
    }
}

/// Dieselben Karten ohne eigene Liste, für mehrere Spalten nebeneinander auf dem iPad.
@available(iOS 18.0, *)
struct CardColumn<Content: View>: View {
    private let side: CGFloat
    private let content: Content

    /// `side`: Abstand der Karten zum Rand, wenn die Spalte selbst keinen hat.
    init(side: CGFloat = 0, @ViewBuilder content: () -> Content) {
        self.side = side
        self.content = content()
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            Group(sections: content) { sections in
                ForEach(sections) { section in
                    CardSection(section: section, isFirst: section.id == sections.first?.id, side: side, isList: false)
                }
            }
        }
        .buttonStyle(.borderless)
        .tint(Theme.accent)
    }
}

/// Setzt eine Zeile: in der Liste über deren Abstände und Hintergrund, in einer Spalte selbst.
private struct PlacedRow<Backdrop: View>: ViewModifier {
    let insets: EdgeInsets
    let isList: Bool
    @ViewBuilder let backdrop: () -> Backdrop

    func body(content: Content) -> some View {
        if isList {
            content
                .listRowInsets(insets)
                .listRowBackground(backdrop())
                .listRowSeparator(.hidden)
        } else {
            content
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(insets)
                .background { backdrop() }
        }
    }
}

/// Überschrift, Zeilen und Fußtext eines Abschnitts. Aufeinanderfolgende Zeilen bilden eine Karte, freie Zeilen stehen dazwischen.
@available(iOS 18.0, *)
private struct CardSection: View {
    let section: SectionConfiguration
    let isFirst: Bool
    /// Abstand der Karten zum Seitenrand.
    let side: CGFloat
    var isList = true

    var body: some View {
        // Den Fußtext von den Zeilen trennen, gleich wo das System ihn einsortiert.
        let rows = section.content.filter { !$0.containerValues.rowIsFooter }
        let footer = section.content.filter { $0.containerValues.rowIsFooter } + Array(section.footer)
        if !section.header.isEmpty {
            VStack(alignment: .leading, spacing: 0) { ForEach(section.header) { $0 } }
                .font(Typo.sectionLabel)
                .foregroundStyle(Theme.textSecondary)
                .textCase(nil)
                .accessibilityAddTraits(.isHeader)
                .modifier(PlacedRow(insets: EdgeInsets(top: isFirst ? (isList ? Space.m : 0) : Space.l + 2, leading: side + Space.xs,
                                                       bottom: rows.isEmpty ? 0 : Space.s, trailing: side + Space.xs), isList: isList) { Color.clear })
        }
        ForEach(rows) { row in
            CardRow(row: row, place: place(of: row, in: rows), side: side, isList: isList)
        }
        if !footer.isEmpty {
            VStack(alignment: .leading, spacing: 0) { ForEach(footer) { $0 } }
                .font(Typo.meta)
                .foregroundStyle(Theme.textSecondary)
                .modifier(PlacedRow(insets: EdgeInsets(top: Space.s, leading: side + Space.xs, bottom: 0, trailing: side + Space.xs),
                                    isList: isList) { Color.clear })
        }
    }

    private func place(of row: Subview, in rows: [Subview]) -> CardRow.Place {
        guard let index = rows.firstIndex(where: { $0.id == row.id }) else { return CardRow.Place() }
        func isCard(_ position: Int) -> Bool {
            rows.indices.contains(position) && !rows[position].containerValues.rowIsFree
        }
        func startsCard(_ position: Int) -> Bool {
            !isCard(position - 1) || rows[position].containerValues.rowLink == .newCard
        }
        let starts = startsCard(index)
        return CardRow.Place(startsCard: starts, endsCard: !isCard(index + 1) || startsCard(index + 1),
                             gap: index > rows.startIndex ? Space.s + 2 : section.header.isEmpty && (isList || !isFirst) ? Space.m : 0,
                             hasLine: !starts && row.containerValues.rowLink == .line)
    }
}

@available(iOS 18.0, *)
private struct CardRow: View {
    struct Place {
        var startsCard = true
        var endsCard = true
        /// Abstand nach oben, wenn die Zeile eine neue Karte beginnt oder frei steht.
        var gap: CGFloat = 0
        var hasLine = false
    }

    let row: Subview
    let place: Place
    let side: CGFloat
    let isList: Bool

    var body: some View {
        let values = row.containerValues
        let isFree = values.rowIsFree
        let insets = values.rowInsets ?? (isFree ? EdgeInsets() : EdgeInsets(top: 12, leading: 15, bottom: 12, trailing: 15))
        let gap = isFree || place.startsCard ? place.gap : 0
        row.modifier(PlacedRow(insets: EdgeInsets(top: gap + insets.top, leading: side + insets.leading,
                                                  bottom: insets.bottom, trailing: side + insets.trailing), isList: isList) {
            if isFree {
                Color.clear
            } else {
                CardSlice(fill: values.rowFill, place: place).padding(.top, gap).padding(.horizontal, side)
            }
        })
    }
}

/// Stück der Karte hinter einer Zeile: oben und unten gerundet nur am Anfang und Ende der Karte.
@available(iOS 18.0, *)
private struct CardSlice: View {
    let fill: RowFill?
    let place: CardRow.Place

    var body: some View {
        let top = place.startsCard ? Radius.l : 0
        let bottom = place.endsCard ? Radius.l : 0
        let shape = UnevenRoundedRectangle(topLeadingRadius: top, bottomLeadingRadius: bottom, bottomTrailingRadius: bottom,
                                           topTrailingRadius: top, style: .continuous)
        let border = fill?.border ?? Theme.separator
        shape
            .fill(fill?.color ?? Theme.surface)
            .overlay(alignment: .leading) { if fill?.isSelected == true { Theme.sky.frame(width: 4) } }
            .overlay(alignment: .top) { if place.hasLine { border.frame(height: 1) } }
            .overlay {
                // Rand nur außen: an den Übergängen zur Nachbarzeile liegt er außerhalb des sichtbaren Stücks.
                shape.strokeBorder(border, lineWidth: 1)
                    .padding(.top, place.startsCard ? 0 : -2)
                    .padding(.bottom, place.endsCard ? 0 : -2)
            }
            .clipShape(shape)
    }
}
