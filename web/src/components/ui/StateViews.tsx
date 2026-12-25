'use client';

interface LoadingSkeletonProps {
  rows?: number;
  variant?: 'cards' | 'list';
}

export function LoadingSkeleton({ rows = 6, variant = 'cards' }: LoadingSkeletonProps) {
  if (variant === 'list') {
    return (
      <div className="d-flex flex-column gap-3" aria-busy="true" aria-label="Yükleniyor">
        {Array.from({ length: rows }).map((_, index) => (
          <div key={index} className="mf-skeleton" style={{ height: '72px' }} />
        ))}
      </div>
    );
  }

  return (
    <div className="row g-3" aria-busy="true" aria-label="Yükleniyor">
      {Array.from({ length: rows }).map((_, index) => (
        <div key={index} className="col-12 col-md-6 col-xl-4">
          <div className="mf-surface p-3 h-100">
            <div className="mf-skeleton mb-3" style={{ height: '132px' }} />
            <div className="mf-skeleton mb-2" style={{ height: '20px', width: '75%' }} />
            <div className="mf-skeleton" style={{ height: '14px', width: '55%' }} />
          </div>
        </div>
      ))}
    </div>
  );
}

export function EmptyState({
  title,
  hint,
  icon = 'bi-inbox',
}: {
  title: string;
  hint: string;
  icon?: string;
}) {
  return (
    <div className="mf-surface p-5 text-center">
      <i className={`bi ${icon} fs-1 mf-muted d-block mb-3`} aria-hidden="true" />
      <h2 className="h5 mb-2">{title}</h2>
      <p className="mf-muted mb-0">{hint}</p>
    </div>
  );
}

export function ErrorAlert({
  title,
  message,
  retryLabel = 'Tekrar Dene',
  onRetry,
}: {
  title: string;
  message: string;
  retryLabel?: string;
  onRetry?: () => void;
}) {
  return (
    <div className="alert alert-danger d-flex flex-wrap align-items-center justify-content-between gap-2" role="alert">
      <div>
        <strong className="d-block">{title}</strong>
        <span className="small">{message}</span>
      </div>
      {onRetry && (
        <button type="button" className="btn btn-outline-light btn-sm" onClick={onRetry}>
          <i className="bi bi-arrow-clockwise me-1" aria-hidden="true" />
          {retryLabel}
        </button>
      )}
    </div>
  );
}
