import { describe, expect, it } from 'vitest';
import { diaryMediaOptions, diaryMediaProblem, durationText, splitDiaryMedia, DIARY_VIDEO_MAX_MB } from '../webapp/util/diaryMedia';

const media = (id: string, kind: 'photo' | 'video' | 'document', extra: Record<string, unknown> = {}) => ({
  id, kind, state: 'stored' as const, caption: null, originalName: `${id}.bin`, capturedAt: null,
  createdAt: `2026-11-0${id.length}T08:00:00Z`, durationSeconds: null, ...extra,
});

describe('Bautagebuch: Fotos und Videos', () => {
  it('formatiert Videolängen', () => {
    expect(durationText(null)).toBe('');
    expect(durationText(0)).toBe('');
    expect(durationText(42)).toBe('0:42');
    expect(durationText(125)).toBe('2:05');
    expect(durationText(3725)).toBe('1:02:05');
  });

  it('bietet nur hochgeladene Fotos und Videos an, neueste zuerst, Videos mit Länge', () => {
    const options = diaryMediaOptions([
      media('a', 'photo', { caption: 'Bad OG' }),
      media('bb', 'video', { originalName: 'Einbau.mp4', durationSeconds: 95 }),
      media('ccc', 'document'),
      media('dddd', 'photo', { state: 'awaitingUpload' }),
    ]);
    expect(options.map((o) => o.key)).toEqual(['bb', 'a']);
    expect(options[0].text).toBe('Video: Einbau.mp4');
    expect(options[0].additionalText).toContain('1:35');
    expect(options[1].text).toBe('Bad OG');
  });

  it('trennt die Auswahl in Fotos und Videos', () => {
    const files = [media('p1', 'photo'), media('v1', 'video'), media('v2', 'video')];
    expect(splitDiaryMedia(['p1', 'v1', 'unbekannt', 'v1'], files)).toEqual({ photoFileIds: ['p1', 'unbekannt'], videoFileIds: ['v1'] });
  });

  it('lehnt Dokumente und zu große Videos ab', () => {
    expect(diaryMediaProblem({ name: 'plan.pdf', type: 'application/pdf', size: 10 })).toContain('weder Foto noch Video');
    expect(diaryMediaProblem({ name: 'IMG_1.HEIC', type: '', size: 10 })).toBeNull();
    expect(diaryMediaProblem({ name: 'clip.mov', type: 'video/quicktime', size: 5 * 1024 * 1024 })).toBeNull();
    expect(diaryMediaProblem({ name: 'lang.mp4', type: 'video/mp4', size: (DIARY_VIDEO_MAX_MB + 1) * 1024 * 1024 })).toContain('größer als');
  });
});
