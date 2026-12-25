import { describe, expect, it } from 'vitest';
import type { CartItem, RecentlyViewedModItem } from '@/lib/api/contracts';
import {
  addRecentlyViewedMod,
  calculateStarPercent,
  formatCartModlistTxt,
  getInitials,
  isSafeHttpUrl,
  MAX_RECENT_MODS,
} from '@/lib/playerHelpers';

function makeRecent(index: number): RecentlyViewedModItem {
  return {
    id: `mod-${index}`,
    gameSlug: 'skyrim-se',
    gameName: 'Skyrim SE',
    slug: `sample-mod-${index}`,
    title: `Sample Mod ${index}`,
    thumbnailUrl: `/images/mods/mod-${index}.jpg`,
    isPaid: false,
    priceCents: 0,
    viewedAt: `2026-12-23T12:0${index % 10}:00.000Z`,
  };
}

describe('Player UX helpers', () => {
  it('calculates safe integer star breakdown percentages', () => {
    expect(calculateStarPercent(0, 0)).toBe(0);
    expect(calculateStarPercent(5, 0)).toBe(0);
    expect(calculateStarPercent(-2, 10)).toBe(0);
    expect(calculateStarPercent(3, 4)).toBe(75);
    expect(calculateStarPercent(1, 3)).toBe(33);
    expect(calculateStarPercent(15, 10)).toBe(100);
    expect(calculateStarPercent(Number.NaN, 10)).toBe(0);
  });

  it('dedupes recently viewed mods, moves revisited items to front, and caps at 8', () => {
    let list: RecentlyViewedModItem[] = [];
    for (let i = 1; i <= 10; i += 1) {
      list = addRecentlyViewedMod(list, makeRecent(i));
    }

    expect(MAX_RECENT_MODS).toBe(8);
    expect(list).toHaveLength(8);
    expect(list[0].id).toBe('mod-10');
    expect(list[7].id).toBe('mod-3');

    const revisited = addRecentlyViewedMod(list, { ...makeRecent(5), title: 'Sample Mod 5 Updated' });
    expect(revisited).toHaveLength(8);
    expect(revisited[0].id).toBe('mod-5');
    expect(revisited[0].title).toBe('Sample Mod 5 Updated');
    expect(revisited.filter((item) => item.id === 'mod-5')).toHaveLength(1);
  });

  it('formats cart modlist.txt output cleanly for empty and populated carts', () => {
    expect(formatCartModlistTxt([], 'tr')).toContain('boş');
    expect(formatCartModlistTxt([], 'en')).toContain('empty');

    const items: CartItem[] = [
      {
        id: 'mod-1',
        kind: 'mod',
        modId: 'guid-1',
        gameSlug: 'cyberpunk-2077',
        modSlug: 'hyperion-pack',
        title: 'Hyperion Cyberware Pack',
        priceCents: 990,
        authorName: 'Vex',
      },
      {
        id: 'pack-1',
        kind: 'modpack',
        modPackId: 'pack-guid',
        title: 'Night City Starter',
        priceCents: 1500,
      },
    ];

    const trOutput = formatCartModlistTxt(items, 'tr');
    expect(trOutput).toContain('1. [Mod] Hyperion Cyberware Pack | Vex (₺9,90) - cyberpunk-2077/hyperion-pack');
    expect(trOutput).toContain('2. [ModPack] Night City Starter (₺15,00) - pack-guid');
    expect(trOutput).toContain('Ara Toplam: ₺24,90');

    const enOutput = formatCartModlistTxt(items, 'en');
    expect(enOutput).toContain('Subtotal: $24.90');
  });

  it('validates safe URLs and extracts profile initials', () => {
    expect(isSafeHttpUrl('https://example.com/pic.png')).toBe(true);
    expect(isSafeHttpUrl('http://localhost:5080/a.png')).toBe(true);
    expect(isSafeHttpUrl('/images/mods/nordic-ui-clean.jpg')).toBe(true);
    expect(isSafeHttpUrl('//evil.example/a.png')).toBe(false);
    expect(isSafeHttpUrl('/\\evil.example/a.png')).toBe(false);
    expect(isSafeHttpUrl('javascript:alert(1)')).toBe(false);
    expect(isSafeHttpUrl('data:text/html,<script>')).toBe(false);
    expect(isSafeHttpUrl('')).toBe(false);

    expect(getInitials('Ahmet Yilmaz')).toBe('AY');
    expect(getInitials('Vex')).toBe('VE');
    expect(getInitials('   ')).toBe('MF');
  });
});
