import { describe, expect, it } from 'vitest';
import { CENTRAL, checkForm, formPresets, lines, missingDetails, move, newKey, presetFields, toField, toRow, unusedStandard, type FormDraft } from '../webapp/util/inquiryForms';
import { typesAfterAllowing } from '../webapp/util/inquiryMails';

const draft = (change: Partial<FormDraft> = {}): FormDraft => ({
  name: 'Website', title: 'Estrich anfragen', confirmByMail: true, statusPage: true, color: '#0a6ed1', privacyUrl: null, responsibleUserId: CENTRAL, sitesText: '', notifyText: 'info@example.com', fields: presetFields('site'), ...change,
});

describe('Webformulare', () => {
  it('jede Vorlage ist sofort speicherbar und erlaubt eine Rückmeldung', () => {
    for (const p of formPresets) {
      const fields = presetFields(p.key);
      const mail = fields.some((f) => f.key === 'email');
      expect(checkForm(draft({ fields, confirmByMail: mail, statusPage: mail })), p.key).toBeNull();
      expect(fields.some((f) => f.required && (f.key === 'email' || f.key === 'phone')), p.key).toBe(true);
    }
  });

  it('Wunschtermin ist ein freiwilliges Datum', () => {
    expect(presetFields('site').find((f) => f.key === 'desiredStart')).toMatchObject({ kind: 'date', required: false, label: 'Wunschtermin' });
  });

  it('fragt beim Umwandeln nur ab, was fehlt', () => {
    const full = { callerName: 'Markus Huber', callerPhone: '0871 123456', callerEmail: 'a@example.org', siteStreet: 'Am Hang 3', sitePostalCode: '84028', siteCity: 'Landshut', areaSquareMeters: 0, screedType: 'Heizestrich', desiredStart: '2027-01-11' };
    expect(missingDetails(full)).toEqual([]);
    expect(missingDetails({ ...full, callerPhone: null, siteCity: '', areaSquareMeters: null })).toEqual(['phone', 'siteCity', 'areaSquareMeters']);
  });

  it('prüft Rückmeldeweg, Bezeichnungen, Auswahl, Adressen und Farbe', () => {
    const fields = presetFields('site');
    expect(checkForm(draft({ fields: fields.filter((f) => f.key !== 'email' && f.key !== 'phone') }))).toContain('E-Mail');
    expect(checkForm(draft({ fields: presetFields('callback') }))).toContain('Bestätigung');
    expect(checkForm(draft({ fields: [...fields, toRow({ key: 'frage1', label: ' ', kind: 'text' })] }))).toContain(`Feld ${fields.length + 1}`);
    expect(checkForm(draft({ fields: [...fields, toRow({ key: 'frage1', label: 'Etage', kind: 'select' })] }))).toContain('Etage');
    expect(checkForm(draft({ notifyText: 'info@example.com\nbuero' }))).toContain('buero');
    expect(checkForm(draft({ notifyText: '' }))).toContain('Zentrale');
    expect(checkForm(draft({ notifyText: '', responsibleUserId: 'u1' }))).toBeNull();
    expect(checkForm(draft({ responsibleUserId: '' }))).toContain('zuständige Person');
    expect(checkForm(draft({ color: 'blau' }))).toContain('Farbe');
    expect(checkForm(draft({ privacyUrl: 'javascript:alert(1)' }))).toContain('https://');
  });

  it('Felder verschieben, ergänzen und zurückwandeln', () => {
    const rows = presetFields('short');
    expect(move(rows, 0, -1)).toBe(rows);
    expect(move(rows, 0, 1).map((r) => r.key).slice(0, 2)).toEqual(['email', 'name']);
    expect(newKey([{ key: 'frage1' }])).toBe('frage2');
    expect(unusedStandard(rows).map((f) => f.key)).not.toContain('email');
    expect(toField({ ...toRow({ key: 'frage1', label: ' Etage ', kind: 'select' }), optionText: 'EG\n\n OG ' })).toEqual({ key: 'frage1', label: 'Etage', kind: 'select', required: false, half: false, help: null, options: ['EG', 'OG'], placeholder: null });
    expect(lines('a@example.com; b@example.com\n')).toEqual(['a@example.com', 'b@example.com']);
  });

  it('Freigabe der Bestätigung schaltet keine weiteren automatischen E-Mails ein', () => {
    expect(typesAfterAllowing({ automaticEnabled: false, automaticTypes: ['acceptance'] })).toEqual(['inquiries']);
    expect(typesAfterAllowing({ automaticEnabled: true, automaticTypes: ['inquiries'] }, 'inquiryUpdates')).toEqual(['inquiries', 'inquiryUpdates']);
    expect(typesAfterAllowing({ automaticEnabled: true, automaticTypes: ['acceptance'] })).toEqual(['acceptance', 'inquiries']);
  });
});
