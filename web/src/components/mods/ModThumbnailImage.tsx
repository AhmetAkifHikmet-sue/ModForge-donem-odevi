'use client';

import { useEffect, useState } from 'react';

interface ModThumbnailImageProps {
  src?: string | null;
  fallbackSrc?: string | null;
  alt: string;
  className?: string;
}

export function ModThumbnailImage({
  src,
  fallbackSrc,
  alt,
  className = 'mf-media-cover',
}: ModThumbnailImageProps) {
  const [currentSrc, setCurrentSrc] = useState<string | null>(src || fallbackSrc || null);
  const [stage, setStage] = useState<'primary' | 'retried' | 'fallback' | 'none'>('primary');

  useEffect(() => {
    setCurrentSrc(src || fallbackSrc || null);
    setStage(src ? 'primary' : fallbackSrc ? 'fallback' : 'none');
  }, [src, fallbackSrc]);

  if (!currentSrc || stage === 'none') {
    return null;
  }

  const handleError = () => {
    if (stage === 'primary' && src) {
      const separator = src.includes('?') ? '&' : '?';
      setStage('retried');
      setCurrentSrc(`${src}${separator}v=2`);
      return;
    }

    if ((stage === 'primary' || stage === 'retried') && fallbackSrc && fallbackSrc !== src) {
      setStage('fallback');
      setCurrentSrc(fallbackSrc);
      return;
    }

    setStage('none');
    setCurrentSrc(null);
  };

  return (
    <img
      src={currentSrc}
      alt={alt}
      className={className}
      loading="lazy"
      decoding="async"
      onError={handleError}
    />
  );
}
