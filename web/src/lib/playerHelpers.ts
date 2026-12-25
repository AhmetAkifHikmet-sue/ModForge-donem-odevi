import { formatBytes } from './api/apiClient';
import { STORAGE_KEYS } from './api/constants';
import type { CartItem, ModFile, RecentlyViewedModItem } from './api/contracts';
import { formatPrice } from './commerce';
import type { Locale } from './i18n/dictionaries';

export const MAX_RECENT_MODS = 8;

export function addRecentlyViewedMod(
  existing: RecentlyViewedModItem[],
  item: RecentlyViewedModItem,
  maxItems: number = MAX_RECENT_MODS
): RecentlyViewedModItem[] {
  const safeLimit = Number.isFinite(maxItems) && maxItems > 0 ? Math.floor(maxItems) : MAX_RECENT_MODS;
  const deduped = existing.filter((entry) => entry.id !== item.id);
  return [item, ...deduped].slice(0, safeLimit);
}

export function loadRecentlyViewedMods(): RecentlyViewedModItem[] {
  if (typeof window === 'undefined') return [];
  try {
    const raw = window.localStorage.getItem(STORAGE_KEYS.recentMods);
    if (!raw) return [];
    const parsed = JSON.parse(raw) as unknown;
    if (!Array.isArray(parsed)) return [];
    return parsed
      .filter(
        (entry): entry is RecentlyViewedModItem =>
          typeof entry === 'object' &&
          entry !== null &&
          typeof (entry as RecentlyViewedModItem).id === 'string' &&
          typeof (entry as RecentlyViewedModItem).slug === 'string' &&
          typeof (entry as RecentlyViewedModItem).gameSlug === 'string' &&
          typeof (entry as RecentlyViewedModItem).title === 'string'
      )
      .slice(0, MAX_RECENT_MODS);
  } catch {
    return [];
  }
}

export function saveRecentlyViewedMod(
  item: Omit<RecentlyViewedModItem, 'viewedAt'> & { viewedAt?: string }
): RecentlyViewedModItem[] {
  const record: RecentlyViewedModItem = {
    ...item,
    viewedAt: item.viewedAt ?? new Date().toISOString(),
  };
  const next = addRecentlyViewedMod(loadRecentlyViewedMods(), record, MAX_RECENT_MODS);
  if (typeof window !== 'undefined') {
    try {
      window.localStorage.setItem(STORAGE_KEYS.recentMods, JSON.stringify(next));
    } catch {
      // Ignore storage quota errors in restricted browsing contexts.
    }
  }
  return next;
}

export function clearRecentlyViewedMods(): void {
  if (typeof window === 'undefined') return;
  try {
    window.localStorage.removeItem(STORAGE_KEYS.recentMods);
  } catch {
    // Ignore storage access errors.
  }
}

export function calculateStarPercent(count: number, total: number): number {
  if (!Number.isFinite(count) || !Number.isFinite(total) || total <= 0 || count <= 0) {
    return 0;
  }
  const pct = (count / total) * 100;
  return Math.max(0, Math.min(100, Math.round(pct)));
}

export function formatCartModlistTxt(items: CartItem[], locale: Locale = 'tr'): string {
  const isEn = locale === 'en';
  if (items.length === 0) {
    return isEn ? '# ModForge Cart Modlist (empty)\n' : '# ModForge Sepet Mod Listesi (boş)\n';
  }

  const lines: string[] = [
    isEn ? '# ModForge Cart Modlist' : '# ModForge Sepet Mod Listesi',
    `# ${isEn ? 'Total items' : 'Toplam öğe'}: ${items.length}`,
    '',
  ];

  items.forEach((item, index) => {
    const typeLabel = item.kind === 'modpack' ? 'ModPack' : item.kind === 'plan' ? 'Plan' : 'Mod';
    const refPart =
      item.gameSlug && item.modSlug
        ? `${item.gameSlug}/${item.modSlug}`
        : item.modId ?? item.modPackId ?? item.planId ?? item.id;
    const priceLabel = formatPrice(item.priceCents, locale);
    const authorPart = item.authorName ? ` | ${item.authorName}` : '';
    lines.push(`${index + 1}. [${typeLabel}] ${item.title}${authorPart} (${priceLabel}) - ${refPart}`);
  });

  const subtotal = items.reduce((sum, item) => sum + Math.max(0, item.priceCents), 0);
  lines.push('');
  lines.push(`# ${isEn ? 'Subtotal' : 'Ara Toplam'}: ${formatPrice(subtotal, locale)}`);
  return `${lines.join('\n')}\n`;
}

export function isSafeHttpUrl(rawUrl: string): boolean {
  const trimmed = rawUrl.trim();
  if (!trimmed) return false;
  if (trimmed.startsWith('/')) {
    return !trimmed.startsWith('//') && !trimmed.startsWith('/\\');
  }
  try {
    const parsed = new URL(trimmed);
    return parsed.protocol === 'https:' || parsed.protocol === 'http:';
  } catch {
    return false;
  }
}

export function getInitials(displayName: string): string {
  const parts = displayName
    .trim()
    .split(/\s+/)
    .filter(Boolean);
  if (parts.length === 0) return 'MF';
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase();
  return `${parts[0][0] ?? ''}${parts[parts.length - 1][0] ?? ''}`.toUpperCase();
}

export function triggerTextFileDownload(
  fileName: string,
  content: string,
  mimeType: string = 'text/plain;charset=utf-8'
): void {
  if (typeof window === 'undefined' || typeof document === 'undefined') return;
  const blob = new Blob([content], { type: mimeType });
  const objectUrl = URL.createObjectURL(blob);
  const anchor = document.createElement('a');
  anchor.href = objectUrl;
  anchor.download = fileName;
  document.body.appendChild(anchor);
  anchor.click();
  anchor.remove();
  window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
}

export interface CustomLoadOrderEntry {
  modId: string;
  modTitleSnapshot: string;
  pinnedVersion: string;
  isRequired: boolean;
  loadOrder: number;
  installNotes?: string | null;
}

export interface VersionDiffField {
  key:
    | 'version'
    | 'category'
    | 'fileSizeBytes'
    | 'sha256Hex'
    | 'scanStatus'
    | 'downloadCount'
    | 'createdAtUtc'
    | 'changelog';
  label: string;
  valueA: string;
  valueB: string;
  isDifferent: boolean;
}

const FILE_CATEGORY_TEXT: Record<number, { tr: string; en: string }> = {
  1: { tr: 'Ana Dosya', en: 'Main File' },
  2: { tr: 'Opsiyonel', en: 'Optional' },
  3: { tr: 'Güncelleme', en: 'Update' },
  4: { tr: 'Eski Sürüm', en: 'Old File' },
  5: { tr: 'Diğer', en: 'Miscellaneous' },
};

const SCAN_STATUS_TEXT: Record<number, { tr: string; en: string }> = {
  1: { tr: 'Beklemede', en: 'Pending' },
  2: { tr: 'Taranıyor', en: 'Scanning' },
  3: { tr: 'Temiz', en: 'Clean' },
  4: { tr: 'Tehlikeli', en: 'Infected' },
  5: { tr: 'Başarısız', en: 'Failed' },
};

export function reorderArray<T>(list: readonly T[], fromIndex: number, toIndex: number): T[] {
  if (
    fromIndex === toIndex ||
    fromIndex < 0 ||
    toIndex < 0 ||
    fromIndex >= list.length ||
    toIndex >= list.length
  ) {
    return [...list];
  }
  const next = [...list];
  const [moved] = next.splice(fromIndex, 1);
  next.splice(toIndex, 0, moved);
  return next;
}

export function buildCustomLoadOrderTxt(
  title: string,
  gameSlug: string,
  gameVersion: string,
  items: readonly CustomLoadOrderEntry[],
  locale: Locale = 'tr'
): string {
  const isEn = locale === 'en';
  const safeTitle = title.trim() || (isEn ? 'Collection' : 'Koleksiyon');
  const safeGame = gameSlug.trim() || '-';
  const safeVersion = gameVersion.trim() || '-';

  const lines: string[] = [
    isEn ? '# ModForge Custom Load Order' : '# ModForge Özel Yükleme Sırası',
    `# ${isEn ? 'Collection' : 'Koleksiyon'}: ${safeTitle}`,
    `# ${isEn ? 'Game' : 'Oyun'}: ${safeGame} (${safeVersion})`,
    `# ${isEn ? 'Total Mods' : 'Toplam Mod'}: ${items.length}`,
    '',
  ];

  if (items.length === 0) {
    lines.push(isEn ? '# (No mods in load order)' : '# (Yükleme sırasında mod yok)');
    return `${lines.join('\n')}\n`;
  }

  items.forEach((item, index) => {
    const reqTag = item.isRequired
      ? isEn
        ? 'Required'
        : 'Zorunlu'
      : isEn
        ? 'Optional'
        : 'Opsiyonel';
    const note = item.installNotes?.trim();
    const noteSuffix = note ? ` | ${isEn ? 'Note' : 'Not'}: ${note}` : '';
    lines.push(
      `${index + 1}. ${item.modTitleSnapshot} [v${item.pinnedVersion}] (${reqTag})${noteSuffix}`
    );
  });

  return `${lines.join('\n')}\n`;
}

export function buildVersionDiffFields(
  versionA: ModFile,
  versionB: ModFile,
  locale: Locale = 'tr'
): VersionDiffField[] {
  const isEn = locale === 'en';
  const langKey = isEn ? 'en' : 'tr';
  const dateLocale = isEn ? 'en-US' : 'tr-TR';

  const formatCategory = (cat: number) =>
    FILE_CATEGORY_TEXT[cat]?.[langKey] ?? (isEn ? 'Other' : 'Diğer');

  const formatScan = (status: number) =>
    SCAN_STATUS_TEXT[status]?.[langKey] ?? (isEn ? 'Pending' : 'Beklemede');

  const formatDate = (iso: string) => {
    const parsed = new Date(iso);
    if (Number.isNaN(parsed.getTime())) return iso || '-';
    return parsed.toLocaleDateString(dateLocale, {
      year: 'numeric',
      month: 'short',
      day: '2-digit',
    });
  };

  const changelogA = (versionA.changelog ?? '').trim();
  const changelogB = (versionB.changelog ?? '').trim();

  return [
    {
      key: 'version',
      label: isEn ? 'Version' : 'Sürüm',
      valueA: `v${versionA.version}`,
      valueB: `v${versionB.version}`,
      isDifferent: versionA.version !== versionB.version,
    },
    {
      key: 'category',
      label: isEn ? 'Category' : 'Kategori',
      valueA: formatCategory(versionA.category),
      valueB: formatCategory(versionB.category),
      isDifferent: versionA.category !== versionB.category,
    },
    {
      key: 'fileSizeBytes',
      label: isEn ? 'File Size' : 'Dosya Boyutu',
      valueA: formatBytes(versionA.fileSizeBytes),
      valueB: formatBytes(versionB.fileSizeBytes),
      isDifferent: versionA.fileSizeBytes !== versionB.fileSizeBytes,
    },
    {
      key: 'sha256Hex',
      label: 'SHA-256',
      valueA: versionA.sha256Hex,
      valueB: versionB.sha256Hex,
      isDifferent: versionA.sha256Hex.toLowerCase() !== versionB.sha256Hex.toLowerCase(),
    },
    {
      key: 'scanStatus',
      label: isEn ? 'Scan Status' : 'Tarama Durumu',
      valueA: formatScan(versionA.scanStatus),
      valueB: formatScan(versionB.scanStatus),
      isDifferent: versionA.scanStatus !== versionB.scanStatus,
    },
    {
      key: 'downloadCount',
      label: isEn ? 'Downloads' : 'İndirme',
      valueA: versionA.downloadCount.toLocaleString(dateLocale),
      valueB: versionB.downloadCount.toLocaleString(dateLocale),
      isDifferent: versionA.downloadCount !== versionB.downloadCount,
    },
    {
      key: 'createdAtUtc',
      label: isEn ? 'Published Date' : 'Yayın Tarihi',
      valueA: formatDate(versionA.createdAtUtc),
      valueB: formatDate(versionB.createdAtUtc),
      isDifferent: versionA.createdAtUtc !== versionB.createdAtUtc,
    },
    {
      key: 'changelog',
      label: isEn ? 'Changelog' : 'Değişiklik Notu',
      valueA: changelogA || (isEn ? '—' : '—'),
      valueB: changelogB || (isEn ? '—' : '—'),
      isDifferent: changelogA !== changelogB,
    },
  ];
}

export function extractFilenameFromDisposition(
  headerValue: string | null | undefined,
  fallback: string
): string {
  const sanitize = (raw: string): string => {
    const base = raw.split(/[\\/]/).pop() ?? '';
    const cleaned = base.replace(/[\u0000-\u001F\u007F"<>|:*?]/g, '').trim();
    if (!cleaned || cleaned === '.' || cleaned === '..') {
      return fallback;
    }
    return cleaned;
  };

  if (!headerValue || !headerValue.trim()) {
    return fallback;
  }

  const utf8Match = headerValue.match(/filename\*\s*=\s*(?:UTF-8|utf-8)''([^;]+)/i);
  if (utf8Match?.[1]) {
    try {
      return sanitize(decodeURIComponent(utf8Match[1].trim()));
    } catch {
      return sanitize(utf8Match[1].trim());
    }
  }

  const quotedMatch = headerValue.match(/filename\s*=\s*"([^"]+)"/i);
  if (quotedMatch?.[1]) {
    return sanitize(quotedMatch[1]);
  }

  const plainMatch = headerValue.match(/filename\s*=\s*([^;\s]+)/i);
  if (plainMatch?.[1]) {
    return sanitize(plainMatch[1]);
  }

  return fallback;
}
