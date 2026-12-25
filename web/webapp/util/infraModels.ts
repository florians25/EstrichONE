/** Typen für Archiv, Backup-Ziele und E-Mail (contracts/openapi/v1.json, Paket infra). Feldnamen 1:1 wie im Vertrag. */

export type ArchiveTrigger = "onUpload" | "onApproval" | "onBauakteCompleted" | "manual";
export type ArchiveRecordStatus = "pending" | "archived" | "failed";

export interface ArchiveConnectionDto {
	address: string; serverName: string; serverVersion: string; caFingerprint: string; fingerprintDisplay: string;
	pairedAt: string; lastContactAt: string | null; lastError: string | null; autoArchive: boolean; notifyEmail: string | null;
	dossierAfterMonths: number | null;
}

export interface ArchiveVerification {
	at: string; ok: boolean; ledgerEntries: number; ledgerHead: string; objectsChecked: number; bytesChecked: number; deleted: number;
	errors: string[];
}

export interface ArchiveServerStatus {
	role: string; name: string; version: string; now: string; clientId: string; clientName: string; pairedAt: string;
	archive: { objects: number; bytes: number; deleted: number; ledgerEntries: number; ledgerHead: string } | null;
	lastVerification: ArchiveVerification | null; diskFreeBytes: number | null; diskTotalBytes: number | null;
}

export interface ArchiveOverview {
	connected: boolean; connection: ArchiveConnectionDto | null; server: ArchiveServerStatus | null;
	counts: { pending: number; archived: number; failed: number };
}

export interface ArchiveRuleDto { documentType: string; label: string; enabled: boolean; retentionYears: number; trigger: ArchiveTrigger }

export interface ArchiveRecordDto {
	id: string; fileId: string; bauakteId: string | null; documentType: string; documentTypeLabel: string; name: string; sha256: string;
	sizeBytes: number; retentionYears: number; trigger: ArchiveTrigger; status: ArchiveRecordStatus; attempts: number; nextAttemptAt: string;
	lastError: string | null; queuedAt: string; archivedAt: string | null; retainUntil: string | null; ledgerSeq: number | null;
	ledgerHash: string | null; archiveServerName: string | null;
}

export interface BackupRunInfoDto { status: string; message: string; at: string }

export interface BackupTargetDto {
	id: string; name: string; address: string; serverVersion: string; fingerprintDisplay: string; pairedAt: string; lastContactAt: string | null;
	lastError: string | null; lastRun: BackupRunInfoDto | null; backupServiceConfigured: boolean;
	remote: { bytes: number; snapshots: number; lastSnapshotAt: string | null; appendOnly: boolean; serverRunning: boolean;
		diskFreeBytes: number | null; diskTotalBytes: number | null } | null;
}

export type MailSecurity = "startTls" | "sslOnConnect" | "none";
export type MailStatus = "queued" | "sent" | "failed" | "skipped";
export type MailTransport = "smtp" | "graph";
export type MailGraphAuth = "secret" | "certificate";

export interface AutomaticMailTypeDto { key: string; name: string; description: string; enabled: boolean }

export interface MailSettingsDto {
	configured: boolean; enabled: boolean; host: string; port: number; security: MailSecurity; userName: string | null; hasPassword: boolean;
	fromAddress: string; fromName: string | null; replyTo: string | null; lastTestAt: string | null; lastTestOk: boolean | null;
	lastTestError: string | null;
	transport: MailTransport; graphTenantId: string | null; graphClientId: string | null; graphAuth: MailGraphAuth; hasGraphSecret: boolean;
	hasGraphCertificate: boolean; graphMailbox: string | null; graphSaveToSentItems: boolean; automaticCustomerMails: boolean;
	automaticTypes: AutomaticMailTypeDto[];
}

export interface MailSenderAddressDto {
	id: string; address: string; displayName: string | null; sendAs: boolean; effectiveName: string; lastTestAt: string | null; lastTestOk: boolean | null;
	lastTestError: string | null;
}

export interface MailSendersDto {
	addresses: MailSenderAddressDto[]; defaultSenderAddress: string | null; senderNameMode: "company" | "userAndCompany"; allowOwnAddress: boolean;
	accountAddress: string; accountReplyTo: string | null; companyName: string; namePreview: string; transport: MailTransport;
}

/** Auswahl „Senden als“; name ist der Anzeigename im Absender (immer der Betrieb). */
export interface MailSenderOption { address: string; name: string; kind: "account" | "list" | "own"; sendAs: boolean; replyTo: string; isDefault: boolean }

export interface GraphConnectionTestResult { ok: boolean; error: string | null; tokenOk: boolean; mailSendGranted: boolean; roles: string[]; hint: string | null }

export interface MailPlaceholderDto { key: string; description: string }

export interface MailSignatureDto {
	enabled: boolean; text: string; html: string; logo: boolean; allowUserSignatures: boolean; customized: boolean; defaultText: string; defaultHtml: string;
	placeholders: MailPlaceholderDto[];
}

export interface MyMailSignatureDto {
	allowed: boolean; customized: boolean; text: string; html: string; companyText: string; companyHtml: string; placeholders: MailPlaceholderDto[];
}

export interface MailSignaturePreview { text: string; html: string }

export interface MailRecipientOption { name: string; address: string; source: string; preselected: boolean }
export interface MailAttachmentOption { key: string; name: string; group: string; sizeBytes: number | null; createdAt: string | null }
export interface CustomerMailTemplateOption { key: string; name: string; subject: string; body: string }

export interface CustomerMailCompose {
	configured: boolean; transport: MailTransport | null; senderAddress: string | null; hint: string | null; recipients: MailRecipientOption[];
	attachments: MailAttachmentOption[]; templates: CustomerMailTemplateOption[]; defaultTemplateKey: string; userEmail: string | null;
	canEditOwnSignature: boolean; senders?: MailSenderOption[] | null; defaultSender?: string | null;
}

export interface CustomerMailPreview { subject: string; html: string; text: string }
export interface CustomerMailSendResponse { outcome: "queued" | "notConfigured" | "automaticDisabled" | "invalid"; mailId: string | null; message: string | null }

export interface CustomerMailHistoryItem {
	id: string; createdAt: string; to: string; cc: string | null; subject: string; status: MailStatus; attempts: number; sentAt: string | null;
	error: string | null; attachmentNames: string | null; senderName: string | null; canRetry: boolean; category: string | null; automatic: boolean;
}

export interface TestMailResult { ok: boolean; error: string | null; at: string }

export interface MailTemplateDto { key: string; name: string; subject: string; body: string; customized: boolean; placeholders: string[] }

/** Zeile der Seite Verwaltung, Versandprotokoll. */
export interface MailLogRow {
	id: string; createdAt: string; to: string; cc: string | null; bcc: string | null; subject: string; source: string | null; fromName: string | null; fromAddress: string | null;
	replyTo: string | null; status: MailStatus; attempts: number; nextAttemptAt: string | null; sentAt: string | null; error: string | null; attachmentNames: string | null;
	automatic: boolean; senderName: string | null; bauakteId: string | null; contactId: string | null; hasContent: boolean;
}
export interface MailLogPage { items: MailLogRow[]; total: number; counts: Record<MailStatus, number> }
export type MailLogAction = "retry" | "cancel" | "delete";

export const triggerText: Record<ArchiveTrigger, string> = {
	onUpload: "Sofort nach dem Hochladen",
	onApproval: "Nach der Freigabe",
	onBauakteCompleted: "Wenn die Bauakte abgeschlossen ist",
	manual: "Nur manuell",
};

export const recordStatus: Record<ArchiveRecordStatus, { text: string; state: string }> = {
	pending: { text: "Wartet", state: "Information" },
	archived: { text: "Archiviert", state: "Success" },
	failed: { text: "Fehlgeschlagen, wird wiederholt", state: "Error" },
};

export type DossierStatus = "archiving" | "archived" | "restoring" | "available" | "unlocked";

export interface DossierDto {
	bauakteId: string; number: string | null; title: string; status: DossierStatus; version: number; filesDone: number; filesTotal: number;
	archivedAt: string | null; availableUntil: string | null; unlockedUntil: string | null; lastError: string | null; readOnly: boolean;
}

export const dossierStatus: Record<DossierStatus, { text: string; state: string }> = {
	archiving: { text: "Wird archiviert", state: "Information" },
	archived: { text: "Archiviert (ausgelagert)", state: "None" },
	restoring: { text: "Wird abgerufen", state: "Information" },
	available: { text: "Abgerufen, nur Ansicht", state: "Success" },
	unlocked: { text: "Entsperrt, Änderungen möglich", state: "Warning" },
};

export type MonitorLevel = "ok" | "warning" | "critical";

export interface MonitoredSystem {
	key: string; name: string; level: MonitorLevel;
	disk: { usedBytes: number; freeBytes: number; totalBytes: number; usedPercent: number; growthBytesPerDay: number | null; daysUntilFull: number | null } | null;
	items: { label: string; value: string; level: MonitorLevel }[];
}

export interface MonitoringOverview { level: MonitorLevel; at: string; systems: MonitoredSystem[]; warnings: string[] }

/** Backup Center: Zeitplan, Sicherungen, Wiederherstellung, Ziele, die ziehen (docs/backup.md). */
export interface BackupPreferences {
	dailyTime: string; incrementalEveryHours: number; keepDaily: number; keepWeekly: number; keepMonthly: number; keepYearly: number;
	notifyAdmins: boolean; notifyOnSuccess: boolean; weeklyRestoreTest: boolean;
}
export interface BackupSnapshot { id: string; shortId: string; time: string; kind: "full" | "incremental"; files: number | null; bytes: number | null; addedBytes: number | null }
export interface BackupRepositorySnapshots { key: string; label: string; snapshots: BackupSnapshot[] }
export interface BackupSnapshotsResponse { updatedAt: string | null; repositories: BackupRepositorySnapshots[] }
export interface RestoreProgress {
	status: "requested" | "running" | "restored" | "completed" | "failed"; scope: "full" | "file"; snapshot: string; phase: string; percent: number;
	message: string; at: string; startedAt: string | null; requestedBy: string | null;
}
export interface BackupMirrorReport { snapshots: number; bytes: number; lastSnapshotAt: string | null; diskFreeBytes: number | null; diskTotalBytes: number | null; version: string | null; error: string | null; filesCopied: number | null }
export interface BackupMirrorDto {
	id: string; name: string; targetName: string | null; createdAt: string; paired: boolean; codeExpiresAt: string | null; lastSeenAt: string | null;
	reachable: boolean; lastReport: BackupMirrorReport | null;
}
export interface BackupMirrorsResponse { available: boolean; mirrors: BackupMirrorDto[] }
export interface CreateBackupMirrorResponse { mirror: BackupMirrorDto; code: string; serverUrl: string; command: string }
