'use client';

import { useMemo, useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { EmptyState } from '@/components/ui/StateViews';
import type { ModCollectionItem } from '@/lib/api/contracts';
import type { Locale } from '@/lib/i18n/dictionaries';
import {
  buildCustomLoadOrderTxt,
  reorderArray,
  triggerTextFileDownload,
} from '@/lib/playerHelpers';

interface CollectionLoadOrderViewerProps {
  collectionTitle: string;
  gameSlug: string;
  gameVersion: string;
  initialItems: ModCollectionItem[];
  locale: Locale;
}

export function CollectionLoadOrderViewer({
  collectionTitle,
  gameSlug,
  gameVersion,
  initialItems,
  locale,
}: CollectionLoadOrderViewerProps) {
  const { showToast } = useAppAuth();
  const isEn = locale === 'en';

  const baselineItems = useMemo(
    () =>
      [...initialItems]
        .sort((a, b) => a.loadOrder - b.loadOrder)
        .map((item, idx) => ({ ...item, loadOrder: idx + 1 })),
    [initialItems]
  );

  const [items, setItems] = useState<ModCollectionItem[]>(baselineItems);
  const [draggedIndex, setDraggedIndex] = useState<number | null>(null);
  const [dragOverIndex, setDragOverIndex] = useState<number | null>(null);

  const hasChanges = useMemo(() => {
    if (items.length !== baselineItems.length) return true;
    return items.some((item, idx) => item.id !== baselineItems[idx]?.id);
  }, [items, baselineItems]);

  const applyReorder = (fromIndex: number, toIndex: number) => {
    setItems((prev) =>
      reorderArray(prev, fromIndex, toIndex).map((item, idx) => ({
        ...item,
        loadOrder: idx + 1,
      }))
    );
  };

  const handleMoveStep = (index: number, delta: -1 | 1) => {
    const target = index + delta;
    if (target < 0 || target >= items.length) return;
    applyReorder(index, target);
  };

  const handleDragStart = (event: React.DragEvent<HTMLDivElement>, index: number) => {
    setDraggedIndex(index);
    event.dataTransfer.effectAllowed = 'move';
    event.dataTransfer.setData('text/plain', String(index));
  };

  const handleDragOver = (event: React.DragEvent<HTMLDivElement>, index: number) => {
    event.preventDefault();
    event.dataTransfer.dropEffect = 'move';
    if (dragOverIndex !== index) {
      setDragOverIndex(index);
    }
  };

  const handleDrop = (event: React.DragEvent<HTMLDivElement>, targetIndex: number) => {
    event.preventDefault();
    if (draggedIndex !== null) {
      applyReorder(draggedIndex, targetIndex);
    }
    setDraggedIndex(null);
    setDragOverIndex(null);
  };

  const handleDragEnd = () => {
    setDraggedIndex(null);
    setDragOverIndex(null);
  };

  const handleResetOrder = () => {
    setItems(baselineItems);
    showToast(
      isEn ? 'Load order reset to curator defaults.' : 'Yükleme sırası özgün küratör sırasına döndürüldü.',
      'info'
    );
  };

  const handleDownloadCustomOrder = () => {
    const content = buildCustomLoadOrderTxt(collectionTitle, gameSlug, gameVersion, items, locale);
    triggerTextFileDownload('custom-load-order.txt', content);
    showToast(
      isEn ? 'custom-load-order.txt downloaded.' : 'custom-load-order.txt indirildi.',
      'success'
    );
  };

  return (
    <section className="mf-surface p-4 d-flex flex-column gap-3">
      <div className="d-flex flex-wrap justify-content-between align-items-center gap-3">
        <div>
          <div className="d-flex flex-wrap align-items-center gap-2">
            <h2 className="h5 mb-0">
              {isEn ? 'Pinned Mod List' : 'Sabitlenmiş Mod Listesi'} ({items.length})
            </h2>
            {hasChanges && (
              <span className="badge mf-badge-accent">
                {isEn ? 'Custom Order' : 'Özel Sıra'}
              </span>
            )}
          </div>
          <p className="small mf-muted mb-0 mt-1">
            {isEn
              ? 'Drag & drop or use ↑/↓ buttons to test your own load order locally, then download custom-load-order.txt.'
              : 'Kendi yükleme sıranızı denemek için sürükle-bırak veya ↑/↓ butonlarını kullanın ve custom-load-order.txt dosyasını indirin.'}
          </p>
        </div>

        <div className="d-flex flex-wrap gap-2">
          <button
            type="button"
            className="btn btn-outline-secondary btn-sm"
            disabled={!hasChanges}
            onClick={handleResetOrder}
          >
            <i className="bi bi-arrow-counterclockwise me-1" aria-hidden="true" />
            {isEn ? 'Reset Order' : 'Sırayı Sıfırla'}
          </button>
          <button
            type="button"
            className="btn mf-btn-accent btn-sm"
            disabled={items.length === 0}
            onClick={handleDownloadCustomOrder}
          >
            <i className="bi bi-download me-1" aria-hidden="true" />
            custom-load-order.txt
          </button>
        </div>
      </div>

      {items.length === 0 ? (
        <EmptyState
          title={isEn ? 'No mods in this collection' : 'Bu koleksiyonda mod yok'}
          hint={
            isEn
              ? 'The curator has not pinned any mods to this revision yet.'
              : 'Küratör bu revizyona henüz mod sabitlememiş.'
          }
          icon="bi-collection"
        />
      ) : (
        <div className="d-flex flex-column gap-2">
          {items.map((item, idx) => {
            const isDragging = draggedIndex === idx;
            const isDragOver = dragOverIndex === idx && draggedIndex !== idx;
            return (
              <div
                key={item.id}
                draggable
                onDragStart={(e) => handleDragStart(e, idx)}
                onDragOver={(e) => handleDragOver(e, idx)}
                onDragLeave={() => {
                  if (dragOverIndex === idx) setDragOverIndex(null);
                }}
                onDrop={(e) => handleDrop(e, idx)}
                onDragEnd={handleDragEnd}
                className={`mf-elevated mf-dnd-item p-3 d-flex flex-wrap justify-content-between align-items-center gap-2 ${
                  isDragging ? 'mf-dnd-dragging' : ''
                } ${isDragOver ? 'mf-dnd-over' : ''}`}
                aria-grabbed={isDragging}
              >
                <div className="d-flex align-items-start gap-2 min-w-0 flex-grow-1">
                  <i
                    className="bi bi-grip-vertical mf-muted mt-1 flex-shrink-0"
                    aria-hidden="true"
                  />
                  <span className="badge text-bg-secondary mt-1 flex-shrink-0">#{item.loadOrder}</span>
                  <div className="min-w-0">
                    <strong className="d-block text-break">{item.modTitleSnapshot}</strong>
                    {item.installNotes && (
                      <div className="small mf-muted mt-1">{item.installNotes}</div>
                    )}
                  </div>
                </div>

                <div className="d-flex flex-wrap gap-2 align-items-center flex-shrink-0">
                  <span className="badge text-bg-dark">v{item.pinnedVersion}</span>
                  <span className={`badge ${item.isRequired ? 'mf-badge-clean' : 'text-bg-secondary'}`}>
                    {item.isRequired ? (isEn ? 'Required' : 'Zorunlu') : isEn ? 'Optional' : 'Opsiyonel'}
                  </span>
                  <div className="btn-group btn-group-sm" role="group" aria-label={isEn ? 'Reorder controls' : 'Sıra kontrolleri'}>
                    <button
                      type="button"
                      className="btn btn-outline-secondary py-0 px-2"
                      disabled={idx === 0}
                      aria-label={isEn ? `Move ${item.modTitleSnapshot} up` : `${item.modTitleSnapshot} yukarı taşı`}
                      onClick={() => handleMoveStep(idx, -1)}
                    >
                      <i className="bi bi-arrow-up" aria-hidden="true" />
                    </button>
                    <button
                      type="button"
                      className="btn btn-outline-secondary py-0 px-2"
                      disabled={idx === items.length - 1}
                      aria-label={isEn ? `Move ${item.modTitleSnapshot} down` : `${item.modTitleSnapshot} aşağı taşı`}
                      onClick={() => handleMoveStep(idx, 1)}
                    >
                      <i className="bi bi-arrow-down" aria-hidden="true" />
                    </button>
                  </div>
                </div>
              </div>
            );
          })}
        </div>
      )}
    </section>
  );
}
