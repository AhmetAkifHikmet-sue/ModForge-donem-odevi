import { describe, expect, it } from 'vitest';
import { formatBytes, formatCompactNumber } from '@/lib/api/apiClient';
import { getDictionary, isValidLocale } from '@/lib/i18n/dictionaries';

describe('Frontend utilities and i18n dictionaries', () => {
  it('validates supported locales and resolves Turkish/English dictionaries', () => {
    expect(isValidLocale('tr')).toBe(true);
    expect(isValidLocale('en')).toBe(true);
    expect(isValidLocale('de')).toBe(false);
    expect(getDictionary('tr').nav.games).toBe('Oyunlar');
    expect(getDictionary('en').nav.games).toBe('Games');
  });

  it('formats byte sizes and compact download counts accurately', () => {
    expect(formatBytes(0)).toBe('0 B');
    expect(formatBytes(2048)).toBe('2.0 KB');
    expect(formatCompactNumber(950)).toBe('950');
    expect(formatCompactNumber(14230)).toBe('14.2K');
    expect(formatCompactNumber(2400000)).toBe('2.4M');
  });
});
