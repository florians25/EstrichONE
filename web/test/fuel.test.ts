import { describe, expect, it } from 'vitest';
import {
  allowedDecisions, checkItem, consumption, defaultRange, fuelQuery, fuelStatus, itemsTotal, itemsText, km, liters, monthText, parseNumber, pricesText,
  settleText, statisticRows, summaryTable, timeText, warningSummary,
  type FuelReceiptResponse,
} from '../webapp/util/fuel';
import { navigation, routes } from '../webapp/util/routes';
import { filterPermissions, modulesOfPath, pathEnabled } from '../webapp/util/modules';

const r = (over: Partial<FuelReceiptResponse>): FuelReceiptResponse => ({
  id: 'x', number: 'TB-2026-0001', vehicleId: 'v', vehicleName: 'Sprinter 3', vehicleIdentifier: 'LA-EB 300', userId: 'u', userName: 'Max Huber',
  date: '2026-11-18', odometerKm: 48210, liters: 61.37, amountGross: 104.27, pricePerLiter: 1.699, fuelType: 'diesel', paymentMethod: 'fuelCard',
  station: null, notes: null, imageFileId: 'f', imageStored: true, status: 'new', statusText: 'Neu', rejectionReason: null, checkedByName: null,
  checkedAt: null, settledByName: null, settledAt: null, distanceKm: null, consumptionPer100Km: null, warnings: [], source: 'ios', canEdit: true,
  createdAt: '2026-11-18T10:00:00Z', version: 1, time: '07:12:00', items: [], ...over,
});

describe('Tankbelege', () => {
  it('Status: erstattet bei privat ausgelegt, sonst gebucht', () => {
    expect(fuelStatus('settled', 'private').text).toBe('Erstattet');
    expect(fuelStatus('settled', 'fuelCard').text).toBe('Gebucht');
    expect(fuelStatus('rejected', 'private')).toEqual({ text: 'Abgelehnt', tone: 'Error' });
    expect(settleText([r({ paymentMethod: 'private' })])).toBe('Als erstattet markieren');
    expect(settleText([r({}), r({ paymentMethod: 'companyCard' })])).toBe('Als gebucht markieren');
    expect(settleText([r({}), r({ paymentMethod: 'private' })])).toBe('Als erstattet bzw. gebucht markieren');
  });

  it('Entscheidungen nur, wenn sie für alle gewählten Belege passen', () => {
    expect(allowedDecisions([])).toEqual([]);
    expect(allowedDecisions([r({ status: 'new' })])).toEqual(['check', 'reject']);
    expect(allowedDecisions([r({ status: 'checked' })])).toEqual(['reject', 'settle', 'reopen']);
    expect(allowedDecisions([r({ status: 'new' }), r({ status: 'checked' })])).toEqual(['reject']);
    expect(allowedDecisions([r({ status: 'settled' })])).toEqual([]);
  });

  it('Positionen: Zahlen wie getippt, Literpreis und Plausibilität, Summe', () => {
    expect(parseNumber('41,20 L')).toBe(41.2);
    expect(parseNumber('1.234,56 €')).toBe(1234.56);
    expect(parseNumber('81.2')).toBe(81.2);
    expect(parseNumber('')).toBeNull();
    expect(checkItem({ kind: 'diesel', use: 'vehicle', liters: '40', amount: '81,20', stated: '2,03' })).toEqual({ error: null, hint: null });
    expect(checkItem({ kind: 'diesel', use: 'vehicle', liters: '60', amount: '30', stated: '' }).hint).toContain('ungewöhnlich');
    expect(checkItem({ kind: 'diesel', use: 'vehicle', liters: '40', amount: '81,20', stated: '1,95' }).hint).toContain('laut Beleg 1,950 €/l');
    expect(checkItem({ kind: 'diesel', use: 'canister', liters: '', amount: '50' }).error).toBe('Bitte die Menge in Litern angeben.');
    expect(checkItem({ kind: 'carWash', use: 'vehicle', liters: '5', amount: '12', stated: '' }).error).toBe('Bei einer Wäsche gibt es keine Liter.');
    expect(checkItem({ kind: 'carWash', use: 'vehicle', liters: '', amount: '12', stated: '' })).toEqual({ error: null, hint: null });
    expect(checkItem({ kind: 'adBlue', use: 'vehicle', liters: '10', amount: '', stated: '' }).error).toBe('Bitte den Betrag angeben.');
    expect(itemsTotal([{ amount: '81,20' }, { amount: '50,75' }, { amount: '' }])).toBe(131.95);
    expect(itemsText([{ kind: 'diesel', use: 'vehicle', liters: 40 }, { kind: 'diesel', use: 'canister', liters: 25 }, { kind: 'carWash', use: 'vehicle', liters: null }]))
      .toBe('40 l Diesel, 25 l Diesel (Kanister), Wäsche');
    expect(pricesText([{ pricePerLiter: 2.03, statedPricePerLiter: null }, { pricePerLiter: 2.031, statedPricePerLiter: 2.03 }, { pricePerLiter: null, statedPricePerLiter: null }]))
      .toBe('2,030 €/l');
    expect(timeText('07:12:00')).toBe('07:12');
    expect(timeText(null)).toBe('');
  });

  it('Summen je Mitarbeiter und Monat mit Summenzeile', () => {
    const t = summaryTable({ from: '2026-10-01', to: '2026-11-30', months: ['2026-10', '2026-11'], receipts: 3, liters: 100, total: 300,
      monthTotals: [200, 100], rows: [{ userId: 'a', userName: 'Anton Beispiel', months: [200, 0], total: 200, liters: 60, receipts: 2 },
        { userId: 'b', userName: 'Berta Muster', months: [0, 100], total: 100, liters: 40, receipts: 1 }] });
    expect(t.columns).toEqual(['Oktober', 'November']);
    expect(t.rows.map((r) => r.name)).toEqual(['Anton Beispiel', 'Berta Muster', 'Summe']);
    expect(t.rows[2]).toEqual({ name: 'Summe', values: [200, 100], total: 300, isTotal: true });
    expect(summaryTable({ from: '2025-12-01', to: '2026-01-31', months: ['2025-12', '2026-01'], receipts: 0, liters: 0, total: 0, monthTotals: [0, 0], rows: [] }))
      .toEqual({ columns: ['Dezember 2025', 'Januar 2026'], rows: [] });
  });

  it('Filter und Zeitraum', () => {
    expect(defaultRange('2026-11-20')).toEqual({ from: '2026-10-01', to: '2026-11-20' });
    expect(defaultRange('2026-01-05')).toEqual({ from: '2025-12-01', to: '2026-01-05' });
    expect(fuelQuery({ from: '2026-10-01', to: null, vehicleId: '', userId: 'u', status: 'open', paymentMethod: '', warningsOnly: false, station: ' Nord ' }))
      .toEqual({ from: '2026-10-01', to: undefined, vehicleId: undefined, userId: 'u', status: 'open', paymentMethod: undefined, warningsOnly: undefined, station: 'Nord' });
  });

  it('Anzeige: Liter, Kilometer, Verbrauch, Monate, Hinweise', () => {
    expect(liters(61.37)).toBe('61,37 l');
    expect(km(48210)).toBe('48.210 km');
    expect(consumption(11)).toBe('11,0 l/100 km');
    expect(consumption(null)).toBe('keine Angabe');
    expect(monthText('2026-03')).toBe('März 2026');
    expect(warningSummary([{ code: 'missing_image', text: '' }])).toEqual({ text: 'Ohne Foto', tone: 'Warning' });
    expect(warningSummary([{ code: 'consumption_unusual', text: '' }, { code: 'duplicate', text: '' }])).toEqual({ text: '2 Hinweise', tone: 'Error' });
    const rows = statisticRows([{ vehicleId: 'v', vehicleName: 'Sprinter 3', identifier: 'LA-EB 300', receipts: 2, liters: 100, adBlueLiters: 0, cost: 170,
      distanceKm: 800, averageConsumption: 12.5, lastOdometerKm: 1000, months: [
        { month: '2026-10', receipts: 1, liters: 50, adBlueLiters: 0, cost: 85, distanceKm: 400, averageConsumption: 12.5 },
        { month: '2026-11', receipts: 1, liters: 50, adBlueLiters: 0, cost: 85, distanceKm: 400, averageConsumption: 12.5 }] }]);
    expect(rows.map((x) => x.monthText)).toEqual(['November 2026', 'Oktober 2026']);
    expect(rows[0].vehicle).toBe('Sprinter 3 (LA-EB 300)');
  });

  it('Seite im Büro, abschaltbar über das Modul „Tankbelege“', () => {
    const office = navigation.find((e) => e.key === 'groupOffice');
    expect(office?.children?.map((e) => e.key)).toContain('fuelReceipts');
    expect(routes.find((x) => x.name === 'fuelReceipts')).toMatchObject({ pattern: '/tankbelege', permission: 'fuel.record' });
    expect(modulesOfPath('/tankbelege?fahrzeug=1')).toEqual(['fuel']);
    expect(pathEnabled({ fuel: false }, '/tankbelege')).toBe(false);
    expect(filterPermissions({ fuel: false }, ['fuel.record', 'fuel.manage', 'planning.read'])).toEqual(['planning.read']);
  });
});
