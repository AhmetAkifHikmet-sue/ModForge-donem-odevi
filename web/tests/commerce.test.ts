import { describe, expect, it } from 'vitest';
import {
  detectCardBrand,
  formatCardNumber,
  formatPrice,
  passesLuhn,
  uuidv4,
} from '@/lib/commerce';
import { buildSha256VerifyCommand, getInstallGuide } from '@/lib/installGuides';

const ALL_TWELVE_GAMES = [
  'skyrim-se',
  'cyberpunk-2077',
  'baldurs-gate-3',
  'elden-ring',
  'witcher-3',
  'minecraft',
  'gta-v',
  'stardew-valley',
  'bannerlord',
  'rdr2',
  'fallout-4',
  'terraria',
] as const;

describe('Commerce helpers', () => {
  it('formats prices cleanly for tr and en locales including Free', () => {
    expect(formatPrice(0, 'en')).toBe('Free');
    expect(formatPrice(0, 'tr')).toBe('Ücretsiz');
    expect(formatPrice(-100, 'en')).toBe('Free');
    expect(formatPrice(499, 'en')).toBe('$4.99');
    expect(formatPrice(499, 'tr')).toBe('₺4,99');
    expect(formatPrice(1990, 'tr')).toBe('₺19,90');
  });

  it('detects VISA, MASTERCARD, TROY and UNKNOWN card brands', () => {
    expect(detectCardBrand('4532 0151 1283 0366')).toBe('VISA');
    expect(detectCardBrand('5425 2334 3010 9903')).toBe('MASTERCARD');
    expect(detectCardBrand('2221 0000 0000 0000')).toBe('MASTERCARD');
    expect(detectCardBrand('9792 0000 0000 0003')).toBe('TROY');
    expect(detectCardBrand('6011 1111 1111 1117')).toBe('UNKNOWN');
    expect(detectCardBrand('')).toBe('UNKNOWN');
  });

  it('validates card numbers with Luhn checksum', () => {
    expect(passesLuhn('4532 0151 1283 0366')).toBe(true);
    expect(passesLuhn('5425 2334 3010 9903')).toBe(true);
    expect(passesLuhn('9792 0000 0000 0003')).toBe(true);
    expect(passesLuhn('4532 0151 1283 0367')).toBe(false);
    expect(passesLuhn('1234')).toBe(false);
    expect(passesLuhn('')).toBe(false);
  });

  it('formats card numbers into 4-digit spaced groups max 16 digits', () => {
    expect(formatCardNumber('4532015112830366')).toBe('4532 0151 1283 0366');
    expect(formatCardNumber('4532-0151-1283-0366-999')).toBe('4532 0151 1283 0366');
  });

  it('generates RFC4122 v4 UUID idempotency keys', () => {
    const id = uuidv4();
    expect(id).toMatch(/^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i);
  });
});

describe('Per-game install guides', () => {
  it('provides dedicated install guides for all 12 catalog games', () => {
    for (const slug of ALL_TWELVE_GAMES) {
      const guide = getInstallGuide(slug);
      expect(guide.gameSlug).toBe(slug);
      expect(guide.recommendedManager.length).toBeGreaterThan(2);
      expect(guide.targetFolder.length).toBeGreaterThan(2);
      expect(guide.stepsTr.length).toBeGreaterThanOrEqual(3);
      expect(guide.stepsEn.length).toBeGreaterThanOrEqual(3);
    }
  });

  it('returns fallback guide for unknown game slugs and builds safe PowerShell hash command', () => {
    const fallback = getInstallGuide('unknown-indie-game');
    expect(fallback.recommendedManager).toContain('ModForge');
    expect(fallback.stepsTr.length).toBeGreaterThanOrEqual(3);
    expect(buildSha256VerifyCommand('skyui-5.2.zip')).toBe('Get-FileHash "skyui-5.2.zip" -Algorithm SHA256');
    expect(buildSha256VerifyCommand('bad"name.7z')).toBe('Get-FileHash "badname.7z" -Algorithm SHA256');
  });
});
