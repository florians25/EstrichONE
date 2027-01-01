import type { BauakteProject } from "./project";
/** Typen der EstrichONE-API v1 (contracts/openapi/v1.json). Feldnamen 1:1 wie im Vertrag. */

export interface UserSummary {
  id: string;
  displayName: string;
  userName: string;
  email: string | null;
  /** Portalkonto eines Subunternehmers: nur das Subunternehmerportal (/portal). Ältere Server liefern es nicht. */
  isPortalUser?: boolean;
}

export interface WebSessionResponse {
  user: UserSummary;
  mustChangePassword: boolean;
  accessTokenExpiresAt: string;
}

export interface ServerInfo {
  product: string;
  serverName: string;
  serverVersion: string;
  apiVersions: string[];
  minClientVersion: string;
  authMethods: string[];
  instanceEpoch: string;
  setupRequired: boolean;
}

export type BauakteStatus = "inquiry" | "planned" | "inProgress" | "drying" | "completed" | "cancelled";

/** Phase der Bauakte (führend); „status“ bleibt als grobe Abbildung für ältere Apps (docs/bauakte-phasen.md). */
export type BauaktePhase = "inquiry" | "quoted" | "ordered" | "planned" | "inProgress" | "drying" | "readyForCovering" | "accepted" | "invoiced"
  | "review" | "completed" | "declined" | "paused" | "cancelled";

export interface BauakteListItem {
  id: string;
  number: string | null;
  title: string;
  status: BauakteStatus;
  street: string | null;
  postalCode: string | null;
  city: string | null;
  customerId: string | null;
  updatedAt: string;
  version: number;
  responsibleUserId: string | null;
  latitude: number | null;
  longitude: number | null;
  /** Zugeteilt (zuständig, Beteiligter oder eingeplant). Ältere Server liefern das Feld nicht. */
  isAssigned?: boolean | null;
  /** Darf der Benutzer die Bauakte ändern (zugeteilt oder „Alle Bauakten bearbeiten“)? Sonst „Nur ansehen“. */
  canEdit?: boolean | null;
  /** Seit der Phase „Zur Abschlussprüfung“ gesetzt (ältere Apps lesen das frühere Merkmal). */
  reviewRequestedAt?: string | null;
  /** Phase; ältere Server liefern sie nicht (dann aus „status“ abgeleitet, siehe phaseOf). */
  phase?: BauaktePhase;
}

export interface BauakteMapPoint {
  id: string;
  number: string | null;
  title: string;
  status: BauakteStatus;
  street: string | null;
  city: string | null;
  latitude: number;
  longitude: number;
  responsibleUserId: string | null;
  phase?: BauaktePhase;
}

export interface AuditLogItem {
  id: string;
  occurredAt: string;
  action: string;
  actorUserId: string | null;
  actorName: string | null;
  entityType: string | null;
  entityId: string | null;
  ipAddress: string | null;
  details: Record<string, string | null>;
}

export interface AuditLogPage {
  items: AuditLogItem[];
  nextCursor: string | null;
}

export interface BauaktePage {
  items: BauakteListItem[];
  nextCursor: string | null;
}

export interface BauakteDetail extends BauakteListItem {
  /** Grund des Merkmals „Zur Abschlussprüfung“. */
  reviewReason?: string | null;
  latitude: number | null;
  longitude: number | null;
  description: string | null;
  templateKey: string | null;
  responsibleUserId: string | null;
  createdByUserId: string;
  createdAt: string;
  /** Anzeigename des Anlegenden zum Zeitpunkt der Anlage; ältere Bauakten und Server ohne Namen. */
  createdByName?: string | null;
  /** Wer zuletzt geändert hat (nur Änderungen durch Benutzer; Zeitpunkt ist `updatedAt`). */
  updatedByUserId?: string | null;
  updatedByName?: string | null;
  /** Fester Hinweis zur Herkunft (aus Anfrage übernommen), nicht änderbar. */
  originNote?: string | null;
  plannedStart: string | null;
  plannedEnd: string | null;
  siteContactName: string | null;
  siteContactPhone: string | null;
  siteContactEmail: string | null;
  siteNotes: string | null;
  cancellationReason: string | null;
  /** Kennwerte des Bauvorhabens (Sync-Feld „project“). */
  project?: BauakteProject | null;
  /** „Erstbegehung nicht erforderlich“ (wer/wann setzt der Server). Ältere Server liefern die Felder nicht. */
  initialInspectionWaived?: boolean;
  initialInspectionWaivedReason?: string | null;
  initialInspectionWaivedByUserId?: string | null;
  initialInspectionWaivedByName?: string | null;
  initialInspectionWaivedAt?: string | null;
  /** Herkunft des Standorts (von Hand oder aus der Adresse); ältere Server liefern das Feld nicht. */
  locationSource?: "none" | "manual" | "address";
  /** Stand der automatischen Standortermittlung aus der Baustellenadresse. */
  geocodeState?: "none" | "pending" | "failed" | "notFound" | "disabled";
}

export type BauakteHintSeverity = "info" | "success" | "warning" | "danger";

export interface BauakteHint {
  kind: string;
  severity: BauakteHintSeverity;
  text: string;
}

export interface BauakteMember {
  userId: string;
  displayName: string;
  email: string | null;
  role: "responsible" | "member";
  isActive: boolean;
}

export type DocumentCategory = "offer" | "order" | "invoice" | "plan" | "delivery" | "acceptance" | "protocol" | "customer" | "office" | "other";

export interface FileResponse {
  id: string;
  bauakteId: string | null;
  kind: "photo" | "video" | "document";
  state: "awaitingUpload" | "stored";
  variants: "notApplicable" | "pending" | "ready" | "failed";
  originalName: string;
  contentType: string;
  sizeBytes: number;
  caption: string | null;
  capturedAt: string | null;
  createdAt: string;
  uploadedByUserId: string;
  category: DocumentCategory | null;
  folder: string | null;
  roomId: string | null;
  workItemId: string | null;
  previousVersionId: string | null;
  latitude: number | null;
  longitude: number | null;
  version: number;
  /** Original liegt nur auf dem Archivserver (Akte ausgelagert); Vorschauen kommen sofort, das Original beim Öffnen. */
  archived?: boolean;
  /** Länge eines Videos in Sekunden, falls beim Hochladen gemeldet. */
  durationSeconds?: number | null;
}

export interface RoleResponse {
  id: string;
  name: string;
  description: string | null;
  isSystem: boolean;
  permissions: string[];
  version: number;
}

export interface UserListItem {
  id: string;
  displayName: string;
  userName: string;
  email: string | null;
  phone: string | null;
  isActive: boolean;
  lastLoginAt: string | null;
  roleIds: string[];
  version: number;
  /** Zwei-Faktor-Anmeldung eingeschaltet. */
  twoFactorEnabled?: boolean;
  /** Zugang zum Subunternehmerportal (Rolle „Subunternehmer“, keine weiteren Rollen). */
  isPortalUser?: boolean;
  /** Fehlgeschlagene Anmeldungen im laufenden Zeitfenster. */
  failedLoginCount?: number;
  /** Automatische Sperre nach zu vielen Fehlversuchen bis zu diesem Zeitpunkt (nicht dasselbe wie deaktiviert). */
  lockedUntil?: string | null;
  lockReason?: string | null;
  /** Zuletzt online (auf wenige Minuten genau); leer bei nie angemeldeten Konten. */
  lastSeenAt?: string | null;
  /** Gerade aktiv. */
  isOnline?: boolean;
  /** Zuletzt benutztes Programm: web, desktop, ios, android, other. */
  lastClient?: string | null;
}

export interface UserWithPassword {
  user: UserListItem;
  oneTimePassword: string;
}

export type DeviceStatus = "pending" | "active" | "locked" | "retired";
export type DeviceKind = "personal" | "pool";

export interface DeviceResponse {
  id: string;
  name: string;
  platform: "ios" | "android" | "windows" | "other";
  kind: DeviceKind;
  status: DeviceStatus;
  model: string | null;
  osVersion: string | null;
  appVersion: string | null;
  assignedUserId: string | null;
  registeredAt: string;
  approvedAt: string | null;
  lastSeenAt: string | null;
  version: number;
}

export interface EnrollmentCodeResponse {
  code: string;
  kind: DeviceKind;
  deviceName: string | null;
  expiresAt: string;
  link: string | null;
}

export interface BackupRunInfo {
  status: string;
  message: string;
  at: string;
}

export interface BackupStatusResponse {
  configured: boolean;
  healthy: boolean;
  summary: string;
  lastRun: BackupRunInfo | null;
  lastSuccess: BackupRunInfo | null;
  lastCheck: BackupRunInfo | null;
  lastRestoreTest: BackupRunInfo | null;
  runRequested: boolean;
}

/** Fehlerformat RFC 9457 mit stabilem `code`. */
export interface Problem {
  status?: number;
  title?: string;
  detail?: string;
  code?: string;
  errors?: Record<string, string[]>;
}

export interface DirectoryUser {
  id: string;
  displayName: string;
  isActive: boolean;
}

export interface BauakteHistoryEntry {
  at: string;
  action: string;
  actorUserId: string | null;
  actorName: string | null;
  text: string;
  changes?: { field: string; label: string; from: string | null; to: string | null }[] | null;
}

export type DiaryWeather = "sunny" | "cloudy" | "rain" | "snow" | "frost" | "wind";

export interface DiaryEntry {
  id: string;
  bauakteId: string;
  authorUserId: string;
  day: string;
  text: string;
  weather: DiaryWeather | null;
  temperatureCelsius: number | null;
  workersPresent: number | null;
  createdAt: string;
  editedAt: string | null;
  version: number;
  startTime: string | null;
  endTime: string | null;
  crew: string | null;
  photoFileIds: string[] | null;
  /** Videos des Tages (ältere Server liefern das Feld nicht). */
  videoFileIds?: string[] | null;
  temperatureNoonCelsius?: number | null;
  precipitation?: import("./diary").DiaryPrecipitation | null;
  wind?: import("./diary").DiaryWind | null;
  staff?: import("./diary").DiaryStaff[] | null;
  equipment?: string[] | null;
  work?: import("./diary").DiaryWork[] | null;
  deliveries?: import("./diary").DiaryDelivery[] | null;
  /** „Was ist noch zu tun?“ (für den nächsten Tag oder Einsatz); fehlt bei älteren Servern. */
  openTasks?: string | null;
  /** „Sonstige Anmerkungen“. */
  remarks?: string | null;
  hindrances?: string | null;
  hindranceNotice?: boolean;
  concerns?: string | null;
  incidents?: string | null;
  instructions?: string | null;
  visitors?: string | null;
  hasSignature?: boolean;
  signedByName?: string | null;
  signedAt?: string | null;
  /** Werte der eigenen Felder (Formular „Bautagebuch“ in den Stammdaten). */
  values?: Record<string, unknown> | null;
  /** Zuletzt von Büro oder Bauleitung ergänzt (nicht vom Verfasser). */
  editedByUserId?: string | null;
  /** Von Büro oder Bauleitung als geprüft vermerkt. */
  reviewedAt?: string | null;
  reviewedByUserId?: string | null;
}

export type CheckResult = "ok" | "notOk" | "notApplicable";

export interface Inspection {
  id: string;
  bauakteId: string;
  kind: "initialInspection" | "cmMeasurement";
  performedByUserId: string;
  performedAt: string;
  correctsInspectionId: string | null;
  remarks: string | null;
  notes?: string | null;
  notRequired: boolean;
  checks: Record<string, CheckResult>;
  photoFileIds: string[];
  location: string | null;
  binder: "cement" | "calciumSulfate" | null;
  heated: boolean | null;
  thicknessMm: number | null;
  measuredCmPercent: number | null;
  limitCmPercent: number | null;
  isReadyForCovering: boolean | null;
}

export type TicketCategory = "signIn" | "sync" | "appError" | "deviceDefect" | "officeIt" | "access" | "other";
export type TicketPriority = "low" | "normal" | "high" | "urgent";
export type TicketStatus = "new" | "inProgress" | "waitingForReporter" | "waitingForSupport" | "resolved" | "closed";

export interface TicketSummary {
  id: string;
  number: string;
  title: string;
  category: TicketCategory;
  priority: TicketPriority;
  status: TicketStatus;
  reporterBlocked: boolean;
  reporterUserId: string | null;
  reporterDisplayName: string | null;
  assigneeUserId: string | null;
  assigneeName: string | null;
  source: "web" | "desktop" | "ios" | "android";
  createdAt: string;
  lastActivityAt: string;
  version: number;
}

export interface TicketComment {
  id: string;
  authorUserId: string;
  authorName: string | null;
  text: string;
  isInternal: boolean;
  createdAt: string;
}

export interface TicketEvent {
  actorUserId: string | null;
  actorName: string | null;
  kind: string;
  fromValue: string | null;
  toValue: string | null;
  at: string;
}

export interface TicketDetail {
  summary: TicketSummary;
  description: string | null;
  deviceId: string | null;
  deviceName: string | null;
  bauakteId: string | null;
  resolution: string | null;
  resolvedAt: string | null;
  closedAt: string | null;
  diagnostics: Record<string, unknown> | null;
  attachmentFileIds: string[];
  comments: TicketComment[];
  events: TicketEvent[];
}

export type ContactKind = "company" | "person";

export interface ContactResponse {
  id: string;
  kind: ContactKind;
  name: string;
  customerNumber: string | null;
  street: string | null;
  postalCode: string | null;
  city: string | null;
  phone: string | null;
  email: string | null;
  notes: string | null;
  version: number;
  phones: ContactPhone[];
  emails: ContactEmail[];
  salutation: string | null;
  title: string | null;
  billingAddress: ContactAddress | null;
  deliveryAddress: ContactAddress | null;
  vatId: string | null;
  taxNumber: string | null;
  preferredChannel: "phone" | "mobile" | "email" | "letter" | null;
  birthday: string | null;
  website: string | null;
  /** „Mit Lexware Office abgleichen“; aus = der Kunde bleibt nur in EstrichONE (wirksam bei eingeschaltetem Modul). */
  lexwareSync?: boolean;
  /** Archiviert (inaktiv): nicht in Auswahllisten und Suche. */
  archivedAt?: string | null;
  /** Kontakt in Lexware Office gelöscht oder archiviert, Kunde wegen Bauakten erhalten (Markierung „In Lexware gelöscht“). */
  lexwareGoneAt?: string | null;
  /** Anonymisiert (DSGVO): Name und Kontaktdaten ersetzt. */
  anonymizedAt?: string | null;
}

export interface CustomerReferenceItem { id: string; text: string; link: string | null }
export interface CustomerReference { kind: string; label: string; count: number; link: string | null; items: CustomerReferenceItem[] }
export interface CustomerReferencesResponse {
  id: string; name: string; customerNumber: string | null; deletable: boolean; confirmText: string; archived: boolean; anonymized: boolean;
  references: CustomerReference[];
}

export interface ContactPhone { kind: "mobile" | "landline" | "office" | "fax" | "private"; number: string; label: string | null }
export interface ContactEmail { address: string; label: string | null }
export interface ContactAddress { name: string | null; street: string | null; postalCode: string | null; city: string | null }

export interface NoteDto {
  id: string;
  bauakteId: string;
  authorUserId: string;
  text: string;
  isPinned: boolean;
  color: string | null;
  createdAt: string;
  editedAt: string | null;
  version: number;
}

export type WorkItemKind = "task" | "defect";
export type WorkItemStatus = "open" | "inProgress" | "done";

export interface WorkItemDto {
  id: string;
  bauakteId: string | null;
  kind: WorkItemKind;
  status: WorkItemStatus;
  title: string;
  description: string | null;
  dueDate: string | null;
  assigneeUserId: string | null;
  createdByUserId: string;
  completedAt: string | null;
  updatedAt: string;
  version: number;
  /** Nummer aus dem Nummernkreis Aufgaben bzw. Mängel (vergibt der Server). */
  number?: string | null;
}

export interface ScreedTypeResponse {
  id: string;
  name: string;
  designation: string | null;
  binder: string;
  isActive: boolean;
}

export type RoomStatus = "planned" | "laid" | "ready";

export interface SectionResponse {
  id: string;
  name: string;
  sortOrder: number;
}

export interface RoomResponse {
  id: string;
  sectionId: string | null;
  name: string;
  floor: string | null;
  areaSquareMeters: number | null;
  screedTypeId: string | null;
  screedTypeName: string | null;
  thicknessMillimeters: number | null;
  insulationMillimeters: number | null;
  underfloorHeating: boolean;
  status: RoomStatus;
  notes: string | null;
  version: number;
}

export interface RoomOverview {
  sections: SectionResponse[];
  rooms: RoomResponse[];
  totalAreaSquareMeters: number;
  heatedAreaSquareMeters: number;
}

export type ResourceKind = "vehicle" | "pump" | "machine";
export type AbsenceKind = "vacation" | "sick" | "training" | "other";

export interface ResourceResponse {
  id: string;
  kind: ResourceKind;
  name: string;
  identifier: string | null;
  notes: string | null;
  isActive: boolean;
  version: number;
  model?: string | null;
  licenseClass?: string | null;
  inspectionDue?: string | null;
  serviceDue?: string | null;
  imageFileId?: string | null;
  documentFileIds?: string[] | null;
  crewId?: string | null;
  /** Inventarnummer aus dem Nummernkreis „Maschinen und Fahrzeuge“. */
  inventoryNumber?: string | null;
  /** Tankgröße in Litern (Plausibilität der Tankbelege). */
  tankCapacityLiters?: number | null;
}

export interface CrewResponse {
  id: string;
  name: string;
  leaderUserId: string | null;
  memberUserIds: string[];
  color: string | null;
  isActive: boolean;
  sortOrder: number;
  version: number;
  /** Mindestbesetzung (Hinweis bei Abwesenheiten). */
  minimumStaff?: number | null;
  /** Kolonnennummer aus dem Nummernkreis „Kolonnen“. */
  number?: string | null;
}

export interface AssignmentView {
  id: string;
  day: string;
  startTime: string | null;
  activity: string;
  bauakteId: string;
  bauakteNumber: string | null;
  bauakteTitle: string;
  bauakteAddress: string | null;
  crewId: string | null;
  crewName: string | null;
  crewColor: string | null;
  people: { id: string; name: string }[];
  resources: { id: string; name: string; kind: ResourceKind }[];
  notes: string | null;
  warnings: string[];
  version: number;
  kind: AssignmentKind;
  endTime: string | null;
  bauakteStatus: BauakteStatus | null;
  bauaktePhase?: BauaktePhase | null;
}

export type AssignmentKind = "screed" | "initialInspection" | "secondInspection" | "cmMeasurement" | "acceptance" | "survey" | "check"
  | "customerAppointment" | "delivery" | "other";

export interface BacklogItem {
  bauakteId: string;
  number: string | null;
  title: string;
  status: BauakteStatus;
  phase?: BauaktePhase;
  street: string | null;
  postalCode: string | null;
  city: string | null;
  plannedStart: string | null;
  plannedEnd: string | null;
  customerName: string | null;
  totalAreaSquareMeters: number;
  screedTypes: string[];
  upcomingAssignments: number;
  nextAssignment: string | null;
}

export interface AbsenceView {
  id: string;
  userId: string;
  userName: string;
  from: string;
  to: string;
  kind: AbsenceKind;
  note: string | null;
  typeId?: string | null;
  label?: string | null;
  color?: string | null;
  halfDayStart?: boolean;
  halfDayEnd?: boolean;
  /** Art, Bemerkung und Farbe ausgeblendet (ohne Recht „Abwesenheitsgründe sehen“): grauer Balken „Abwesend“. */
  masked?: boolean;
}

export interface PlanningRange {
  from: string;
  to: string;
  assignments: AssignmentView[];
  absences: AbsenceView[];
}

export type CallKind = "call" | "inquiry";
export type CallDirection = "inbound" | "outbound";
export type CallSource = "phone" | "email" | "website" | "personal" | "other";
export type CallPriority = "low" | "normal" | "high";
export type InquiryStatus = "open" | "inProgress" | "converted" | "cancelled";

export interface CallResponse {
  id: string;
  kind: CallKind;
  direction: CallDirection;
  source: CallSource;
  priority: CallPriority;
  callerName: string | null;
  callerPhone: string | null;
  callerEmail: string | null;
  company: string | null;
  customerId: string | null;
  customerName: string | null;
  bauakteId: string | null;
  bauakteLabel: string | null;
  subject: string | null;
  notes: string | null;
  followUp: boolean;
  dueDate: string | null;
  nextStep: string | null;
  inquiryStatus: InquiryStatus;
  areaSquareMeters: number | null;
  screedType: string | null;
  desiredStart: string | null;
  siteStreet: string | null;
  sitePostalCode: string | null;
  siteCity: string | null;
  convertedBauakteId: string | null;
  convertedBauakteNumber: string | null;
  /** Fehlt, wenn keine feste Person zuständig ist (Zentrale). */
  handledByUserId?: string | null;
  handledByName: string | null;
  calledAt: string;
  updatedAt: string;
  version: number;
  /** Anfragenummer (nur Anfragen). */
  number?: string | null;
  /** Webformular, aus dem die Anfrage stammt. */
  formId?: string | null;
  formName?: string | null;
  /** Der Kunde hat geschrieben und noch keine Antwort. */
  awaitingReply?: boolean;
}

export type InquiryEntryKind = "received" | "statusChanged" | "note" | "messageToCustomer" | "customerMessage" | "mail" | "assigned" | "converted";

export interface InquiryEntry {
  id: string;
  kind: InquiryEntryKind;
  text: string | null;
  status: InquiryStatus | null;
  userName: string | null;
  at: string;
}

export interface InquiryDetail {
  inquiry: CallResponse;
  answers: { label: string; value: string }[];
  entries: InquiryEntry[];
  files: { id: string; name: string; contentType: string; sizeBytes: number }[];
  /** Link zum Kundenportal; null, wenn es aus ist. */
  statusUrl: string | null;
  canMail: boolean;
  /** E-Mail an den Anfragenden bei neuem Stand. */
  updateMails: "none" | "notReleased" | "on";
}

export type InquiryFieldKind = "text" | "textarea" | "email" | "phone" | "number" | "date" | "select" | "checkbox" | "files";

export interface InquiryFormField {
  key: string;
  label: string;
  kind: InquiryFieldKind;
  required?: boolean;
  help?: string | null;
  options?: string[] | null;
  half?: boolean;
  placeholder?: string | null;
}

export interface InquiryFormDto {
  id: string;
  key: string;
  name: string;
  title: string;
  intro: string | null;
  submitText: string;
  thanksText: string | null;
  consentText: string;
  privacyUrl: string | null;
  color: string;
  showLogo: boolean;
  steps: boolean;
  active: boolean;
  fields: InquiryFormField[];
  sites: string[];
  notifyEmails: string[];
  /** null: Zentrale, nur die Adressen in notifyEmails werden informiert. */
  responsibleUserId: string | null;
  responsibleName: string | null;
  confirmByMail: boolean;
  confirmText: string | null;
  statusPage: boolean;
  version: number;
  updatedAt: string;
  url: string;
  previewUrl: string;
  embedCode: string;
  inquiries: number;
  lastInquiryAt: string | null;
}

export interface ConvertInquiryResponse {
  filesCopied?: number;
  filesFailed?: number;
  inquiry: CallResponse;
  bauakteId: string;
  bauakteNumber: string | null;
}

export interface CompanyResponse {
  name: string;
  street: string | null;
  postalCode: string | null;
  city: string | null;
  phone: string | null;
  email: string | null;
  website: string | null;
  version: number;
}

export type MaterialCategory = "screed" | "binder" | "aggregate" | "insulation" | "membrane" | "edgeStrip" | "additive" | "other";
export type OrderStatus = "draft" | "ordered" | "confirmed" | "partiallyDelivered" | "delivered" | "cancelled";
/** Lieferung auf die Baustelle, ins Lager oder an eine andere Adresse. */
export type DeliveryTarget = "site" | "warehouse" | "other";

export interface SupplierResponse {
  id: string;
  name: string;
  customerNumber: string | null;
  contactName: string | null;
  phone: string | null;
  email: string | null;
  street: string | null;
  postalCode: string | null;
  city: string | null;
  orderNotes: string | null;
  isActive: boolean;
  version: number;
  /** Lieferantennummer aus dem Nummernkreis „Lieferanten“. */
  number?: string | null;
}

export interface MaterialResponse {
  id: string;
  name: string;
  articleNumber: string | null;
  category: MaterialCategory;
  unit: string;
  supplierId: string | null;
  supplierName: string | null;
  price: number | null;
  /** Lagerplatz im eigenen Lager (ordnet die Kommissionierliste); ältere Server liefern ihn nicht. */
  storageLocation?: string | null;
  notes: string | null;
  isActive: boolean;
  version: number;
  /** Eigene Materialnummer aus dem Nummernkreis „Material“ (die Artikelnummer ist die des Lieferanten). */
  number?: string | null;
  /** Beschreibung für den Verkauf (abgeglichen mit Lexware Office). */
  description?: string | null;
  /** Verkaufspreis je Einheit netto (nicht der Einkaufspreis). */
  salesPrice?: number | null;
  taxRate?: number;
}

export interface OrderLineResponse {
  id: string;
  position: number;
  materialId: string | null;
  articleNumber: string | null;
  description: string;
  quantity: number;
  unit: string;
  unitPrice: number | null;
  total: number | null;
  /** Artikel aus „Artikel und Leistungen“ (Lexware Office). */
  catalogItemId?: string | null;
  /** lexware, material oder free. */
  source?: "lexware" | "material" | "free";
  /** Bisher eingegangene Menge (Wareneingang). */
  receivedQuantity?: number;
  /** Aus einer Materialanforderung: Position und Bauakte. */
  requestLineId?: string | null;
  requestBauakteId?: string | null;
  requestBauakte?: string | null;
}

export interface OrderEventResponse {
  at: string;
  kind: "created" | "sent" | "status" | "received" | string;
  text: string;
  userName: string | null;
}

export interface OrderResponse {
  id: string;
  number: string;
  status: OrderStatus;
  supplierId: string;
  supplierName: string;
  supplierCustomerNumber: string | null;
  supplierEmail: string | null;
  supplierPhone: string | null;
  bauakteId: string | null;
  bauakteNumber: string | null;
  bauakteTitle: string | null;
  deliveryDate: string | null;
  deliveryTime: string | null;
  deliveryStreet: string | null;
  deliveryPostalCode: string | null;
  deliveryCity: string | null;
  siteContact: string | null;
  notes: string | null;
  lines: OrderLineResponse[];
  total: number | null;
  createdByUserId: string;
  createdByName: string | null;
  orderedAt: string | null;
  deliveredAt: string | null;
  updatedAt: string;
  version: number;
  deliveryTarget?: DeliveryTarget;
  /** „Ihr Zeichen“ (Angebots- oder Vorgangsnummer des Lieferanten). */
  supplierReference?: string | null;
  shippingMethod?: string | null;
  /** web, ios oder android. */
  source?: string;
  sentAt?: string | null;
  sentTo?: string | null;
  supplierContactName?: string | null;
  statusText?: string;
  /** Verlauf (nur beim Abruf einer einzelnen Bestellung). */
  history?: OrderEventResponse[] | null;
  canEdit?: boolean;
}

/** Stand einer erfassten Position. */
export type MaterialRequestStatus = "requested" | "fromStock" | "ordered" | "delivered" | "done" | "rejected";

export interface MaterialRequestLine {
  id: string;
  position: number;
  catalogItemId: string | null;
  materialId: string | null;
  articleNumber: string | null;
  description: string;
  quantity: number;
  unit: string;
  notes: string | null;
  status: MaterialRequestStatus;
  statusText: string;
  source: "lexware" | "material" | "free";
  orderId: string | null;
  orderNumber: string | null;
  orderStatus: OrderStatus | null;
  deliveryDate: string | null;
  decisionNote: string | null;
  supplierName: string | null;
  /** Materialbedarf: benötigt bis und wer die Zeile erfasst hat. */
  neededBy?: string | null;
  createdByName?: string | null;
  /** Lieferung auf die Baustelle oder Abholung im Lager. */
  deliveryMode?: MaterialDeliveryMode;
  /** Foto zur Position (Datei der Bauakte). */
  photoFileId?: string | null;
  /** Verlauf des Stands, älteste zuerst. */
  history?: MaterialLineEvent[] | null;
  /** Bestellt bei: Händler als freier Text (ohne Bestellung beim Lieferanten). */
  orderedFrom?: string | null;
}

export type MaterialDeliveryMode = "site" | "pickup";

/** Eintrag im Verlauf einer Position. */
export interface MaterialLineEvent {
  status: MaterialRequestStatus;
  statusText: string;
  at: string;
  byName: string | null;
  note: string | null;
}

/** Materialanforderung einer Bauakte. */
export interface MaterialRequest {
  id: string;
  bauakteId: string;
  bauakteNumber: string | null;
  bauakteTitle: string | null;
  requestedByUserId: string;
  requestedByName: string | null;
  requestedAt: string;
  neededBy: string | null;
  notes: string | null;
  source: string;
  lines: MaterialRequestLine[];
  canEdit: boolean;
  version: number;
}

/** Zeile der Disposition (GET material-requests/lines). */
export interface MaterialRequestLineView {
  line: MaterialRequestLine;
  requestId: string;
  bauakteId: string;
  bauakteNumber: string | null;
  bauakteTitle: string | null;
  bauakteAddress: string | null;
  requestedByName: string | null;
  requestedAt: string;
  neededBy: string | null;
  requestNotes: string | null;
}

export interface OrderArticle {
  id: string;
  source: "lexware" | "material";
  name: string;
  articleNumber: string | null;
  description: string | null;
  unit: string;
  price: number | null;
  supplierId: string | null;
  supplierName: string | null;
}

export interface OrderSupplierOption {
  id: string;
  name: string;
  number: string | null;
  customerNumber: string | null;
  contactName: string | null;
  email: string | null;
  phone: string | null;
  orderNotes: string | null;
}

/** GET material-orders/catalog: Lieferanten und Artikel je nach Einstellung. */
export interface OrderCatalogResponse {
  source: "lexware" | "materials" | "both";
  allowFreeLines: boolean;
  lexwareOnlyRequested: boolean;
  suppliers: OrderSupplierOption[];
  articles: OrderArticle[];
  /** Wirksames Lager (Einstellungen › Firma › Lager); Telefon, Ansprechpartner und Zeiten liefern ältere Server nicht. */
  warehouse: { name: string; street: string | null; postalCode: string | null; city: string | null; phone?: string | null; contactName?: string | null; hours?: string | null };
  mailConfigured: boolean;
  shippingMethods: string[];
  canManage: boolean;
}

export interface OrderMailDraft {
  to: string | null;
  subject: string;
  body: string;
  fileName: string;
  mailConfigured: boolean;
  /** Auswahl „Senden als“ (Anzeigename immer der Betrieb). */
  senders?: import("./infraModels").MailSenderOption[] | null;
}

export interface SendOrderResponse {
  order: OrderResponse;
  emailed: boolean;
  mailId: string | null;
  fileName: string | null;
}

/** Nummernkreis (Systemeinstellungen › Nummernkreise). */
export interface NumberRangeResponse {
  key: string;
  label: string;
  group: string;
  pattern: string;
  defaultPattern: string;
  rangeStart: number;
  rangeEnd: number | null;
  nextNumber: number;
  preview: string;
  remaining: number | null;
  capacity: number;
  yearly: boolean;
  maxLength: number;
  editorsMayOverride: boolean;
  version: number;
}
