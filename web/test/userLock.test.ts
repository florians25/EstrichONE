import { describe, expect, it } from 'vitest';
import { isLocked, lockedSummary, lockedUntilText, lockReasonText, userState } from '../webapp/util/userLock';

const now = new Date(2026, 11, 2, 10, 0);

describe('Kontosperre in der Benutzerverwaltung', () => {
  it('unterscheidet aktiv, automatisch gesperrt und deaktiviert', () => {
    const later = new Date(2026, 11, 2, 10, 12).toISOString();
    const earlier = new Date(2026, 11, 2, 9, 50).toISOString();
    expect(userState({ isActive: true }, now)).toBe('active');
    expect(userState({ isActive: true, lockedUntil: later }, now)).toBe('locked');
    expect(userState({ isActive: true, lockedUntil: earlier }, now)).toBe('active');
    expect(userState({ isActive: false, lockedUntil: later }, now)).toBe('inactive');
    expect(isLocked({ isActive: false, lockedUntil: later }, now)).toBe(true);
  });

  it('zeigt das Ende der Sperre mit Uhrzeit, an anderen Tagen mit Datum', () => {
    expect(lockedUntilText(new Date(2026, 11, 2, 10, 12).toISOString(), now)).toBe('Gesperrt bis 10:12 Uhr');
    expect(lockedUntilText(new Date(2026, 11, 3, 0, 5).toISOString(), now)).toBe('Gesperrt bis 03.12.2026, 00:05 Uhr');
  });

  it('nennt den Grund und fasst gesperrte Benutzer zusammen', () => {
    expect(lockReasonText({ isActive: true, lockReason: 'Zu viele Fehlversuche (5 falsche Anmeldungen)' })).toContain('5 falsche');
    expect(lockReasonText({ isActive: true })).toBe('Zu viele Fehlversuche bei der Anmeldung');
    expect(lockedSummary(0)).toBe('');
    expect(lockedSummary(1)).toBe('1 Benutzer nach zu vielen Fehlversuchen gesperrt');
    expect(lockedSummary(3)).toBe('3 Benutzer nach zu vielen Fehlversuchen gesperrt');
  });
});
