using P = EstrichOne.Api.Modules.Access.Exports.Permissions;

namespace EstrichOne.Api.Modules.Access.Exports;

/// <summary>Vorlage für eine neue Rolle (Verwaltung › Rollen und Rechte › Rolle anlegen).</summary>
/// <param name="Key">Fester Schlüssel der Vorlage.</param>
/// <param name="Name">Vorgeschlagener Rollenname.</param>
/// <param name="Description">Wofür die Vorlage gedacht ist.</param>
/// <param name="Permissions">Rechte der Vorlage; sie lassen sich danach in der Rechtematrix anpassen.</param>
public sealed record RoleTemplate(string Key, string Name, string Description, IReadOnlyList<string> Permissions);

/// <summary>
/// Vorlagen je typischer Rolle eines Estrichbetriebs. Baustellenrollen enthalten bewusst keine Rechte aus
/// <see cref="Permissions.LexwareData"/>: Beträge, Belege und Kunden aus Lexware Office bleiben dem Büro vorbehalten.
/// </summary>
public static class RoleTemplates
{
    private static readonly string[] Field =
    [
        P.BauaktenRead, P.BauaktenReadUnassigned, P.BauaktenEdit, P.ContactsRead, P.FilesUpload, P.DocumentsRead, P.NotesWrite, P.DiaryWrite, P.WorkRead,
        P.PlanningRead, P.CalendarRead, P.AbsenceRequest, P.DevicesSelfEnroll, P.ChatUse, P.FuelRecord, P.TimesheetsOwn, P.MaterialsRequest,
    ];

    /// <summary>Bauarbeiter: wie die Standardrolle „Baustelle“ (nur lesen, Tagesbericht, Materialanforderung und Chat).</summary>
    private static readonly string[] Worker = [P.BauaktenRead, P.DiaryWrite, P.FilesUpload, P.MaterialsRequest, P.PlanningOwn, P.ChatUse, P.DevicesSelfEnroll];

    public static IReadOnlyList<RoleTemplate> All { get; } =
    [
        new("bauleitung", "Bauleitung",
            "Bauakten anlegen und vollständig bearbeiten, Einsätze planen, Prüfungen und Freigaben. Belege und Beträge aus Lexware Office nur ansehen.",
        [
            P.BauaktenRead, P.BauaktenReadUnassigned, P.BauaktenReadAll, P.BauaktenCreate, P.BauaktenEdit, P.BauaktenEditAll, P.BauaktenAssign, P.ContactsRead, P.ContactsEdit,
            P.MailSendCustomer, P.MailingsManage, P.FilesUpload, P.FilesDelete, P.DocumentsRead, P.DocumentsApprove, P.NotesWrite, P.DiaryWrite, P.InspectionsWrite, P.WorkRead, P.WorkEdit, P.PlanningRead,
            P.PlanningManage, P.CalendarRead, P.CalendarEdit, P.HrRead, P.AbsenceRequest, P.AbsenceApprove, P.TimesheetsOwn, P.MaterialsRead, P.MaterialsRequest, P.FuelRecord,
            P.MeasurementsRead, P.MeasurementsEdit, P.PlansEdit, P.InvoicesRead, P.LexwareOpen, P.SalesInvoicesRead, P.QuotationsRead, P.PurchasesRead, P.ChatUse, P.DevicesSelfEnroll, P.NotificationsSend,
        ]),
        new("buero", "Büro",
            "Kunden, Bauakten, Planung, Stundenzettel und Material verwalten. Lexware Office vollständig: Belege sehen, öffnen, zuordnen und Kunden übernehmen.",
        [
            P.BauaktenRead, P.BauaktenReadUnassigned, P.BauaktenReadAll, P.BauaktenCreate, P.BauaktenEdit, P.BauaktenEditAll, P.BauaktenDelete, P.BauaktenAssign, P.ContactsRead,
            P.ContactsEdit, P.ContactsDelete, P.MailSendCustomer, P.FilesUpload, P.FilesDelete, P.DocumentsRead, P.NotesWrite, P.DiaryWrite, P.InspectionsWrite, P.WorkRead, P.WorkEdit,
            P.PlanningRead, P.PlanningManage, P.CalendarRead, P.CalendarEdit, P.CalendarAdmin, P.HrRead, P.AbsenceRequest, P.AbsenceApprove, P.TimesheetsOwn, P.TimesheetsEdit, P.TimesheetsRelease,
            P.MaterialsRead, P.MaterialsManage, P.MaterialsRequest, P.FuelRecord, P.FuelManage, P.FuelExport, P.InvoicesRead, P.LexwareOpen,
            P.InvoicesAssign, P.LexwareContacts, P.LexwareArticles, P.QuotationsRead, P.QuotationsPrepare, P.OrderConfirmationsRead, P.OrderConfirmationsEdit,
            P.SalesInvoicesRead, P.SalesInvoicesEdit, P.CreditNotesRead, P.CreditNotesEdit, P.PurchasesRead, P.PurchasesEdit, P.SubcontractorsManage, P.CustomerPortalManage,
            P.ConfirmationsRequest, P.MailingsManage, P.MeasurementsRead, P.MeasurementsEdit, P.PlansEdit, P.ChatUse, P.ChatAdmin, P.DevicesRead, P.DevicesSelfEnroll, P.NotificationsSend,
        ]),
        new("kolonnenfuehrer", "Kolonnenführer",
            "Wie Mitarbeiter Baustelle, dazu Bauakten anlegen, Kollegen zuordnen, Prüfungen erfassen, Aufgaben bearbeiten und Akkord pflegen. Ohne Lexware Office.",
        [
            .. Field, P.BauaktenCreate, P.BauaktenAssign, P.InspectionsWrite, P.WorkEdit, P.TimesheetsPiecework, P.MeasurementsRead, P.MeasurementsEdit, P.PlansEdit,
        ]),
        new("baustelle", "Mitarbeiter Baustelle",
            "Bauakten sehen und zugeteilte dokumentieren (Fotos, Notizen, Bautagebuch), Material anfordern, eigene Stundenzettel und Tankbelege. Ohne Lexware Office und ohne Beträge.",
            Field),
        new("bauarbeiter", "Bauarbeiter",
            "Nur eingeplante Bauakten lesen (Baustelleninfos, Fotos, eigene Einsätze), Tagesberichte schreiben und Material anfordern. Keine Stammdaten, Dokumente, Preise oder Kunden.",
            Worker),
    ];
}
