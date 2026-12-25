'use client';

import { useEffect } from 'react';

export function BootstrapClientLoader() {
  useEffect(() => {
    void import('bootstrap/dist/js/bootstrap.bundle.min.js');
  }, []);

  return null;
}
