import { useId } from 'react';
import type { ModConflict, ModDependency } from '@/lib/api/contracts';
import type { Locale } from '@/lib/i18n/dictionaries';
import { isSafeHttpUrl } from '@/lib/playerHelpers';

interface ModDependencyGraphProps {
  modTitle: string;
  modVersion: string;
  dependencies: ModDependency[];
  conflicts: ModConflict[];
  locale: Locale;
}

interface DepVisualMeta {
  labelTr: string;
  labelEn: string;
  color: string;
  strokeDash?: string;
}

const DEP_META: Record<number, DepVisualMeta> = {
  1: { labelTr: 'Zorunlu', labelEn: 'Required', color: '#14b8a6' },
  2: { labelTr: 'Önerilen', labelEn: 'Recommended', color: '#38bdf8' },
  3: { labelTr: 'Opsiyonel', labelEn: 'Optional', color: '#94a3b8', strokeDash: '4 4' },
};

const CONFLICT_COLOR = '#ef4444';
const ACCENT_COLOR = '#f08a24';

function truncateLabel(text: string, maxLen: number): string {
  const trimmed = text.trim();
  if (trimmed.length <= maxLen) return trimmed;
  return `${trimmed.slice(0, Math.max(1, maxLen - 1)).trimEnd()}…`;
}

export function ModDependencyGraph({
  modTitle,
  modVersion,
  dependencies,
  conflicts,
  locale,
}: ModDependencyGraphProps) {
  const isEn = locale === 'en';
  const titleId = useId();
  const descId = useId();

  const leftCount = dependencies.length;
  const rightCount = conflicts.length;
  const maxRows = Math.max(1, leftCount, rightCount);

  const svgWidth = 860;
  const rowStep = 76;
  const topPadding = 44;
  const bottomPadding = 44;
  const nodeW = 220;
  const nodeH = 54;
  const centerW = 220;
  const centerH = 74;

  const svgHeight = Math.max(220, topPadding + bottomPadding + maxRows * rowStep - (rowStep - nodeH));
  const centerX = (svgWidth - centerW) / 2;
  const centerY = (svgHeight - centerH) / 2;
  const centerLeftX = centerX;
  const centerRightX = centerX + centerW;
  const centerMidY = centerY + centerH / 2;

  const leftX = 24;
  const rightX = svgWidth - 24 - nodeW;

  const getRowY = (index: number, total: number): number => {
    const groupHeight = total * nodeH + (total - 1) * (rowStep - nodeH);
    const startY = (svgHeight - groupHeight) / 2;
    return startY + index * rowStep;
  };

  const resolveDepLink = (dep: ModDependency): { href: string; isExternal: boolean } | null => {
    if (dep.externalUrl && isSafeHttpUrl(dep.externalUrl)) {
      const trimmed = dep.externalUrl.trim();
      const isExternal = /^https?:\/\//i.test(trimmed);
      return { href: trimmed, isExternal };
    }
    if (dep.requiredModId) {
      return { href: `/${locale}/mods/${encodeURIComponent(dep.requiredModId)}`, isExternal: false };
    }
    return null;
  };

  const resolveConflictLink = (conflict: ModConflict): string | null => {
    if (conflict.conflictingModId) {
      return `/${locale}/mods/${encodeURIComponent(conflict.conflictingModId)}`;
    }
    return null;
  };

  const summaryText = isEn
    ? `${modTitle} has ${leftCount} dependency link(s) and ${rightCount} known conflict(s).`
    : `${modTitle} modu için ${leftCount} bağımlılık ve ${rightCount} bilinen çakışma bulunuyor.`;

  return (
    <div className="d-flex flex-column gap-3">
      <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
        <h2 className="h6 mb-0 d-flex align-items-center gap-2">
          <i className="bi bi-diagram-3 text-warning" aria-hidden="true" />
          <span>{isEn ? 'Visual Dependency & Conflict Graph' : 'Görsel Bağımlılık ve Çakışma Grafiği'}</span>
        </h2>
        <div className="d-flex flex-wrap gap-2 small">
          <span className="badge mf-badge-accent">{isEn ? 'Main Mod' : 'Ana Mod'}</span>
          <span className="badge" style={{ backgroundColor: 'rgba(20, 184, 166, 0.16)', color: '#14b8a6', border: '1px solid rgba(20, 184, 166, 0.4)' }}>
            {isEn ? 'Required' : 'Zorunlu'}
          </span>
          <span className="badge" style={{ backgroundColor: 'rgba(56, 189, 248, 0.16)', color: '#38bdf8', border: '1px solid rgba(56, 189, 248, 0.4)' }}>
            {isEn ? 'Recommended' : 'Önerilen'}
          </span>
          <span className="badge" style={{ backgroundColor: 'rgba(148, 163, 184, 0.16)', color: '#94a3b8', border: '1px solid rgba(148, 163, 184, 0.4)' }}>
            {isEn ? 'Optional' : 'Opsiyonel'}
          </span>
          <span className="badge" style={{ backgroundColor: 'rgba(239, 68, 68, 0.16)', color: '#f87171', border: '1px dashed rgba(239, 68, 68, 0.6)' }}>
            {isEn ? 'Conflict' : 'Çakışma'}
          </span>
        </div>
      </div>

      <div className="mf-dep-graph-wrap p-2 overflow-x-auto">
        <svg
          viewBox={`0 0 ${svgWidth} ${svgHeight}`}
          className="d-block mx-auto"
          style={{ width: '100%', minWidth: 560, height: 'auto' }}
          role="group"
          aria-labelledby={`${titleId} ${descId}`}
        >
          <title id={titleId}>{isEn ? `Dependency graph for ${modTitle}` : `${modTitle} bağımlılık grafiği`}</title>
          <desc id={descId}>{summaryText}</desc>

          <defs>
            <marker id="mf-arrow-req" markerWidth="8" markerHeight="8" refX="7" refY="4" orient="auto">
              <path d="M0,0 L8,4 L0,8 Z" fill="#14b8a6" />
            </marker>
            <marker id="mf-arrow-rec" markerWidth="8" markerHeight="8" refX="7" refY="4" orient="auto">
              <path d="M0,0 L8,4 L0,8 Z" fill="#38bdf8" />
            </marker>
            <marker id="mf-arrow-opt" markerWidth="8" markerHeight="8" refX="7" refY="4" orient="auto">
              <path d="M0,0 L8,4 L0,8 Z" fill="#94a3b8" />
            </marker>
            <marker id="mf-arrow-conflict" markerWidth="8" markerHeight="8" refX="7" refY="4" orient="auto">
              <path d="M0,0 L8,4 L0,8 Z" fill={CONFLICT_COLOR} />
            </marker>
          </defs>

          <text x={leftX + nodeW / 2} y={24} textAnchor="middle" fill="#94a3b8" fontSize="11" fontWeight="600">
            {isEn ? 'DEPENDENCIES' : 'BAĞIMLILIKLAR'} ({leftCount})
          </text>
          <text x={rightX + nodeW / 2} y={24} textAnchor="middle" fill="#f87171" fontSize="11" fontWeight="600">
            {isEn ? 'CONFLICTS' : 'ÇAKIŞMALAR'} ({rightCount})
          </text>

          {dependencies.map((dep, idx) => {
            const y = getRowY(idx, leftCount);
            const midY = y + nodeH / 2;
            const meta = DEP_META[dep.type] ?? DEP_META[3];
            const startX = leftX + nodeW;
            const c1X = startX + (centerLeftX - startX) * 0.55;
            const c2X = centerLeftX - (centerLeftX - startX) * 0.45;
            const markerId =
              dep.type === 1 ? 'mf-arrow-req' : dep.type === 2 ? 'mf-arrow-rec' : 'mf-arrow-opt';
            const displayLabel = dep.externalName ?? dep.requiredModId ?? (isEn ? 'Dependency' : 'Bağımlılık');
            const linkInfo = resolveDepLink(dep);

            const nodeContent = (
              <g>
                <rect
                  x={leftX}
                  y={y}
                  width={nodeW}
                  height={nodeH}
                  rx={10}
                  fill="var(--mf-bg-surface)"
                  stroke={meta.color}
                  strokeWidth={1.6}
                  strokeDasharray={meta.strokeDash}
                />
                <text x={leftX + 12} y={y + 21} fill={meta.color} fontSize="10" fontWeight="700">
                  {isEn ? meta.labelEn.toUpperCase() : meta.labelTr.toUpperCase()}
                  {linkInfo?.isExternal ? ' ↗' : linkInfo ? ' →' : ''}
                </text>
                <text x={leftX + 12} y={y + 40} fill="var(--mf-text-primary)" fontSize="12" fontWeight="600">
                  {truncateLabel(displayLabel, 24)}
                </text>
              </g>
            );

            return (
              <g key={dep.id}>
                <path
                  d={`M ${startX} ${midY} C ${c1X} ${midY}, ${c2X} ${centerMidY}, ${centerLeftX - 4} ${centerMidY}`}
                  fill="none"
                  stroke={meta.color}
                  strokeWidth={2}
                  strokeDasharray={meta.strokeDash}
                  markerEnd={`url(#${markerId})`}
                />
                {linkInfo ? (
                  <a
                    href={linkInfo.href}
                    target={linkInfo.isExternal ? '_blank' : undefined}
                    rel={linkInfo.isExternal ? 'noopener noreferrer' : undefined}
                    className="mf-dep-node-link"
                    aria-label={`${displayLabel} (${isEn ? meta.labelEn : meta.labelTr})`}
                  >
                    {nodeContent}
                  </a>
                ) : (
                  nodeContent
                )}
              </g>
            );
          })}

          {conflicts.map((conflict, idx) => {
            const y = getRowY(idx, rightCount);
            const midY = y + nodeH / 2;
            const c1X = centerRightX + (rightX - centerRightX) * 0.45;
            const c2X = rightX - (rightX - centerRightX) * 0.55;
            const displayLabel =
              conflict.externalName ?? conflict.conflictingModId ?? (isEn ? 'Conflicting Mod' : 'Çakışan Mod');
            const internalHref = resolveConflictLink(conflict);

            const nodeContent = (
              <g>
                <rect
                  x={rightX}
                  y={y}
                  width={nodeW}
                  height={nodeH}
                  rx={10}
                  fill="var(--mf-bg-surface)"
                  stroke={CONFLICT_COLOR}
                  strokeWidth={1.6}
                  strokeDasharray="6 4"
                />
                <text x={rightX + 12} y={y + 21} fill="#f59e0b" fontSize="10" fontWeight="700">
                  {isEn ? 'CONFLICT' : 'ÇAKIŞMA'}
                  {internalHref ? ' →' : ''}
                </text>
                <text x={rightX + 12} y={y + 40} fill="var(--mf-text-primary)" fontSize="12" fontWeight="600">
                  {truncateLabel(displayLabel, 24)}
                </text>
              </g>
            );

            return (
              <g key={conflict.id}>
                <path
                  d={`M ${centerRightX} ${centerMidY} C ${c1X} ${centerMidY}, ${c2X} ${midY}, ${rightX - 4} ${midY}`}
                  fill="none"
                  stroke={CONFLICT_COLOR}
                  strokeWidth={2}
                  strokeDasharray="6 4"
                  markerEnd="url(#mf-arrow-conflict)"
                />
                {internalHref ? (
                  <a
                    href={internalHref}
                    className="mf-dep-node-link"
                    aria-label={`${displayLabel} (${isEn ? 'Conflict' : 'Çakışma'})`}
                  >
                    {nodeContent}
                  </a>
                ) : (
                  nodeContent
                )}
              </g>
            );
          })}

          {leftCount === 0 && (
            <text x={leftX + nodeW / 2} y={centerMidY + 4} textAnchor="middle" fill="#64748b" fontSize="12">
              {isEn ? 'Standalone (None)' : 'Ek bağımlılık yok'}
            </text>
          )}
          {rightCount === 0 && (
            <text x={rightX + nodeW / 2} y={centerMidY + 4} textAnchor="middle" fill="#64748b" fontSize="12">
              {isEn ? 'No known conflicts' : 'Çakışma bildirilmedi'}
            </text>
          )}

          <g>
            <rect
              x={centerX}
              y={centerY}
              width={centerW}
              height={centerH}
              rx={14}
              fill="var(--mf-bg-elevated)"
              stroke={ACCENT_COLOR}
              strokeWidth={2.4}
            />
            <text x={centerX + centerW / 2} y={centerY + 26} textAnchor="middle" fill={ACCENT_COLOR} fontSize="10" fontWeight="700">
              {isEn ? 'SELECTED MOD' : 'ANA MOD'} • v{truncateLabel(modVersion, 12)}
            </text>
            <text x={centerX + centerW / 2} y={centerY + 49} textAnchor="middle" fill="var(--mf-text-primary)" fontSize="13.5" fontWeight="700">
              {truncateLabel(modTitle, 24)}
            </text>
          </g>
        </svg>
      </div>

      <p className="visually-hidden">{summaryText}</p>
    </div>
  );
}
