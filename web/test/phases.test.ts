import { describe, expect, it } from 'vitest';
import {
  allPhases, autoPhaseRules, bauaktePhase, closedPhases, nextPhases, phaseFlow, phaseFromStatus, phaseGroups, phaseOf, phaseSteps, nextPhaseAction, setEnabledPhases, visiblePhases, phaseEnabled,
} from '../webapp/util/labels';
import { availableModules, materialMasterHidden, navHidden } from '../webapp/util/modules';

const dash = /[–—·]/;

describe('Phasen der Bauakte', () => {
  it('jede Phase hat Text, Bedeutung, Farbe, Symbol und Gruppe, ohne Gedankenstriche', () => {
    expect(allPhases).toHaveLength(14);
    for (const phase of allPhases) {
      const info = bauaktePhase[phase];
      expect(info.text.length).toBeGreaterThan(3);
      expect(info.description.length).toBeGreaterThan(10);
      expect(info.color).toMatch(/^#[0-9A-F]{6}$/i);
      expect(info.icon).toMatch(/^sap-icon:\/\//);
      expect(phaseGroups.map((g) => g.key)).toContain(info.group);
      expect(info.text + info.description).not.toMatch(dash);
    }
    expect(new Set(allPhases.map((p) => bauaktePhase[p].text)).size).toBe(allPhases.length);
  });

  it('fällt ohne „phase“ (älterer Server) auf den Status zurück', () => {
    expect(phaseOf({ status: 'drying' })).toBe('drying');
    expect(phaseOf({ phase: 'readyForCovering', status: 'drying' })).toBe('readyForCovering');
    expect(phaseOf({ phase: null, status: 'inquiry' })).toBe('inquiry');
    expect(Object.values(phaseFromStatus).every((p) => allPhases.includes(p))).toBe(true);
  });

  it('Statusfluss: erledigt, aktuell, folgend; Sonderphase am Ende', () => {
    const steps = phaseSteps('inProgress');
    expect(steps.map((s) => s.key)).toEqual(phaseFlow);
    expect(steps.find((s) => s.state === 'current')?.key).toBe('inProgress');
    expect(steps.filter((s) => s.state === 'done').map((s) => s.key)).toEqual(['inquiry', 'quoted', 'ordered', 'planned']);
    expect(steps.at(-1)?.last).toBe(true);
    expect(steps.every((s) => !s.special)).toBe(true);
    expect(steps.find((s) => s.key === 'review')?.label).toBe('Zur Abschluss\u00ADprüfung');
    expect(steps.find((s) => s.key === 'ordered')?.stateText).toBe('erledigt');
    const paused = phaseSteps('paused');
    expect(paused.at(-1)).toMatchObject({ key: 'paused', state: 'current', last: true, special: true, stateText: 'Sonderstatus, aktueller Status' });
    expect(paused.some((s) => s.state === 'done')).toBe(false);
    const declined = phaseSteps('declined');
    expect(declined.filter((s) => s.state === 'done').map((s) => s.key)).toEqual(['inquiry', 'quoted']);
    expect(declined.at(-1)).toMatchObject({ key: 'declined', special: true });
    expect(nextPhaseAction('paused')).toBe('Pausieren');
    expect(nextPhaseAction('review')).toBe('Zur Abschlussprüfung');
  });

  it('Statuskonfiguration: nur aktivierte Status, aktueller bleibt sichtbar, nächster Schritt überspringt deaktivierte', () => {
    try {
      setEnabledPhases(['inquiry', 'ordered', 'planned', 'inProgress', 'accepted', 'invoiced', 'completed', 'paused', 'cancelled']);
      expect(phaseEnabled('drying')).toBe(false);
      expect(phaseEnabled('ordered')).toBe(true);
      expect(phaseSteps('inProgress').map((s) => s.key)).toEqual(['inquiry', 'ordered', 'planned', 'inProgress', 'accepted', 'invoiced', 'completed']);
      expect(phaseSteps('drying').map((s) => s.key)).toContain('drying');
      expect(nextPhases('inProgress')).toEqual(['accepted', 'paused']);
      expect(nextPhases('inquiry')).toEqual(['ordered']);
      expect(visiblePhases('review')).toContain('review');
      expect(visiblePhases()).not.toContain('declined');
      // Pflichtstatus bleiben aktiviert, auch wenn der Server sie nicht nennt.
      setEnabledPhases(['inquiry']);
      expect(phaseEnabled('cancelled')).toBe(true);
    } finally {
      setEnabledPhases(null);
    }
    expect(phaseSteps('inProgress')).toHaveLength(11);
  });

  it('Trocknung und Belegreif vom Server deaktiviert: Statuszeile mit neun Schritten, In Ausführung führt zu Abgenommen, nichts hängt', () => {
    try {
      setEnabledPhases(['inquiry', 'quoted', 'ordered', 'planned', 'inProgress', 'accepted', 'invoiced', 'review', 'completed', 'declined', 'paused', 'cancelled']);
      expect(phaseSteps('inProgress').map((s) => s.key)).toEqual(['inquiry', 'quoted', 'ordered', 'planned', 'inProgress', 'accepted', 'invoiced', 'review',
        'completed']);
      expect(nextPhases('inProgress')).toEqual(['accepted', 'paused']);
      // Eine Bauakte, die noch in einem der Status steht, kommt mit dem nächsten Schritt weiter.
      expect(nextPhases('drying')).toEqual(['accepted', 'paused']);
      expect(nextPhases('readyForCovering')).toEqual(['accepted', 'paused']);
      expect(visiblePhases()).not.toContain('drying');
      expect(visiblePhases()).not.toContain('readyForCovering');
    } finally {
      setEnabledPhases(null);
    }
  });

  it('nächste Phasen: vorwärts im Ablauf, Pausieren möglich, Abschließen nur aus der Prüfung', () => {
    expect(nextPhases('inquiry')).toEqual(['quoted', 'ordered', 'declined']);
    expect(nextPhases('planned')).toEqual(['inProgress', 'paused']);
    expect(nextPhases('review')).toEqual(['completed']);
    expect(nextPhases('cancelled')).toEqual([]);
    expect(closedPhases).toEqual(['completed', 'cancelled', 'declined']);
  });

  it('Regeln der automatischen Statuswechsel: Schlüssel wie auf dem Server, Lexware-Regeln gekennzeichnet', () => {
    expect(autoPhaseRules.map((r) => r.key)).toEqual(['quoteSent', 'ordered', 'quoteDeclined', 'scheduled', 'scheduledFromInquiry', 'started',
      'siteActivity', 'screedPlaced', 'readyForCovering', 'accepted', 'invoiced', 'paid']);
    expect(autoPhaseRules.filter((r) => r.lexware).map((r) => r.key)).toEqual(['quoteSent', 'ordered', 'quoteDeclined', 'invoiced', 'paid']);
    expect(autoPhaseRules.some((r) => r.target === 'completed')).toBe(false);
    for (const rule of autoPhaseRules) expect(rule.title + rule.description).not.toMatch(dash);
  });
});

describe('Materialstamm neben Lexware Office', () => {
  it('ausgeblendet mit Lexware Office und Artikelabgleich oder Verkauf, sonst sichtbar; Einstellung blendet wieder ein', () => {
    expect(materialMasterHidden({ lexware: true, lexwareArticles: true }, false)).toBe(true);
    expect(materialMasterHidden({ lexware: true, sales: true }, undefined)).toBe(true);
    expect(materialMasterHidden({ lexware: true }, false)).toBe(false);
    expect(materialMasterHidden({ lexware: false, sales: true }, false)).toBe(false);
    expect(materialMasterHidden({ lexware: true, sales: true }, true)).toBe(false);
    // Belege in Lexware Office: Der Server meldet Verkauf als aus, es zählt nur der Artikelabgleich.
    expect(materialMasterHidden({ lexware: true, sales: false, lexwareArticles: false }, false)).toBe(false);
    expect(materialMasterHidden({ lexware: true, sales: false, lexwareArticles: true }, false)).toBe(true);
    // „Material ausschließlich aus Lexware Office“ blendet den Materialstamm auch bei „trotzdem zeigen“ aus, aber nur mit Artikelabgleich.
    expect(materialMasterHidden({ lexware: true, lexwareArticles: true }, true, true)).toBe(true);
    expect(materialMasterHidden({ lexware: true, sales: true }, true, true)).toBe(false);
    expect(materialMasterHidden({}, false, true)).toBe(false);
  });

  it('Einstellungen › Module: nicht verfügbare Module erscheinen nicht', () => {
    const base = { area: 'office', title: 'x', description: 'x', enabled: false, core: false, requires: [], requiredBy: [] };
    expect(availableModules([{ ...base, key: 'sales', available: false }, { ...base, key: 'purchases' }, { ...base, key: 'lexware', available: true }])
      .map((m) => m.key)).toEqual(['purchases', 'lexware']);
  });

  it('nur der Eintrag Materialstamm verschwindet, Bestellungen, Lieferanten und Artikel bleiben', () => {
    expect(navHidden('/material', true)).toBe(true);
    expect(navHidden('/material/123', true)).toBe(true);
    expect(navHidden('/material', false)).toBe(false);
    expect(navHidden('/bestellungen', true)).toBe(false);
    expect(navHidden('/lieferanten', true)).toBe(false);
    expect(navHidden('/artikel', true)).toBe(false);
  });
});
