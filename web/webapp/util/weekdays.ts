/** Wochentage als Bitmaske der Dauereinsätze (Mo = 1 … So = 64). */
export const WEEKDAYS = ["Mo", "Di", "Mi", "Do", "Fr", "Sa", "So"] as const;

export const maskOf = (days: string[]): number => days.reduce((m, d) => m | (1 << WEEKDAYS.indexOf(d as (typeof WEEKDAYS)[number])), 0);
export const daysOf = (mask: number): string[] => WEEKDAYS.filter((_, i) => (mask & (1 << i)) !== 0);
