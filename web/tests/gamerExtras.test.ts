import { describe, expect, it } from 'vitest';
import type { ModFile } from '@/lib/api/contracts';
import {
  buildCustomLoadOrderTxt,
  buildVersionDiffFields,
  extractFilenameFromDisposition,
  reorderArray,
  type CustomLoadOrderEntry,
} from '@/lib/playerHelpers';

function makeModFile(overrides: Partial<ModFile> = {}): ModFile {
  return {
    id: 'file-1',
    displayName: 'Core Archive',
    fileName: 'core-1.0.0.zip',
    version: '1.0.0',
    category: 1,
    description: 'Initial release',
    changelog: 'First stable build.',
    fileSizeBytes: 1024 * 1024,
    sha256Hex: 'a'.repeat(64),
    scanStatus: 3,
    downloadCount: 150,
    uniqueDownloadCount: 120,
    isPrimary: true,
    createdAtUtc: '2026-12-01T10:00:00.000Z',
    ...overrides,
  };
}

describe('Gamer extra utilities', () => {
  it('reorders arrays immutably and ignores out-of-bounds indices', () => {
    const original = ['a', 'b', 'c', 'd'];

    const movedForward = reorderArray(original, 0, 2);
    expect(movedForward).toEqual(['b', 'c', 'a', 'd']);
    expect(original).toEqual(['a', 'b', 'c', 'd']);

    const movedBackward = reorderArray(original, 3, 1);
    expect(movedBackward).toEqual(['a', 'd', 'b', 'c']);

    expect(reorderArray(original, 1, 1)).toEqual(['a', 'b', 'c', 'd']);
    expect(reorderArray(original, -1, 2)).toEqual(['a', 'b', 'c', 'd']);
    expect(reorderArray(original, 0, 10)).toEqual(['a', 'b', 'c', 'd']);
  });

  it('builds custom-load-order.txt output in TR and EN locales', () => {
    const emptyTr = buildCustomLoadOrderTxt('Kış Paketi', 'skyrim-se', '1.6.1170', [], 'tr');
    expect(emptyTr).toContain('# ModForge Özel Yükleme Sırası');
    expect(emptyTr).toContain('# Koleksiyon: Kış Paketi');
    expect(emptyTr).toContain('Yükleme sırasında mod yok');

    const items: CustomLoadOrderEntry[] = [
      {
        modId: 'm-1',
        modTitleSnapshot: 'SkyUI Enhanced',
        pinnedVersion: '5.2.0',
        isRequired: true,
        loadOrder: 1,
        installNotes: 'Place near top',
      },
      {
        modId: 'm-2',
        modTitleSnapshot: 'Ambient Rain',
        pinnedVersion: '1.1.0',
        isRequired: false,
        loadOrder: 2,
        installNotes: '   ',
      },
    ];

    const enOut = buildCustomLoadOrderTxt('Nordic Pack', 'skyrim-se', '1.6.1170', items, 'en');
    expect(enOut).toContain('# ModForge Custom Load Order');
    expect(enOut).toContain('# Total Mods: 2');
    expect(enOut).toContain('1. SkyUI Enhanced [v5.2.0] (Required) | Note: Place near top');
    expect(enOut).toContain('2. Ambient Rain [v1.1.0] (Optional)');
    expect(enOut).not.toContain('Note:    ');

    const trOut = buildCustomLoadOrderTxt('Nordic Pack', 'skyrim-se', '1.6.1170', items, 'tr');
    expect(trOut).toContain('(Zorunlu) | Not: Place near top');
    expect(trOut).toContain('(Opsiyonel)');
  });

  it('builds version comparison fields and accurately flags differences', () => {
    const base = makeModFile();
    const identicalDiff = buildVersionDiffFields(base, { ...base }, 'tr');
    expect(identicalDiff).toHaveLength(8);
    expect(identicalDiff.every((f) => !f.isDifferent)).toBe(true);

    const updated = makeModFile({
      id: 'file-2',
      version: '2.0.0',
      category: 3,
      fileSizeBytes: 2 * 1024 * 1024,
      sha256Hex: 'b'.repeat(64),
      scanStatus: 1,
      downloadCount: 42,
      createdAtUtc: '2026-12-20T12:00:00.000Z',
      changelog: 'Added HDR shaders.',
    });

    const fields = buildVersionDiffFields(updated, base, 'en');
    const map = new Map(fields.map((f) => [f.key, f]));

    expect(map.get('version')?.isDifferent).toBe(true);
    expect(map.get('version')?.valueA).toBe('v2.0.0');
    expect(map.get('version')?.valueB).toBe('v1.0.0');
    expect(map.get('category')?.valueA).toBe('Update');
    expect(map.get('fileSizeBytes')?.valueA).toBe('2.0 MB');
    expect(map.get('sha256Hex')?.isDifferent).toBe(true);
    expect(map.get('scanStatus')?.valueA).toBe('Pending');
    expect(map.get('scanStatus')?.valueB).toBe('Clean');
    expect(map.get('downloadCount')?.isDifferent).toBe(true);
    expect(map.get('createdAtUtc')?.isDifferent).toBe(true);
    expect(map.get('changelog')?.isDifferent).toBe(true);
    expect(map.get('changelog')?.valueA).toBe('Added HDR shaders.');

    const trimmedSame = buildVersionDiffFields(
      makeModFile({ changelog: '  Same note  ' }),
      makeModFile({ changelog: 'Same note' }),
      'en'
    );
    expect(trimmedSame.find((f) => f.key === 'changelog')?.isDifferent).toBe(false);

    const failedScanEn = buildVersionDiffFields(
      makeModFile({ scanStatus: 5 }),
      makeModFile({ scanStatus: 3 }),
      'en'
    );
    expect(failedScanEn.find((f) => f.key === 'scanStatus')?.valueA).toBe('Failed');

    const failedScanTr = buildVersionDiffFields(
      makeModFile({ scanStatus: 5 }),
      makeModFile({ scanStatus: 3 }),
      'tr'
    );
    expect(failedScanTr.find((f) => f.key === 'scanStatus')?.valueA).toBe('Başarısız');
  });

  it('extracts and sanitizes filenames from Content-Disposition headers', () => {
    expect(
      extractFilenameFromDisposition('attachment; filename="receipt-MF-2026-001.txt"', 'fallback.txt')
    ).toBe('receipt-MF-2026-001.txt');

    expect(
      extractFilenameFromDisposition('attachment; filename=receipt-42.txt', 'fallback.txt')
    ).toBe('receipt-42.txt');

    expect(
      extractFilenameFromDisposition(
        "attachment; filename*=UTF-8''makbuz-%C5%9Fipari%C5%9F.txt",
        'fallback.txt'
      )
    ).toBe('makbuz-şipariş.txt');

    expect(
      extractFilenameFromDisposition('attachment; filename="../../etc/passwd"', 'fallback.txt')
    ).toBe('passwd');

    expect(
      extractFilenameFromDisposition('attachment; filename=".."', 'fallback.txt')
    ).toBe('fallback.txt');

    expect(extractFilenameFromDisposition(null, 'fallback.txt')).toBe('fallback.txt');
    expect(extractFilenameFromDisposition('   ', 'fallback.txt')).toBe('fallback.txt');
    expect(extractFilenameFromDisposition('inline', 'fallback.txt')).toBe('fallback.txt');
  });
});
