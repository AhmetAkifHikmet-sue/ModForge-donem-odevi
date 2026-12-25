import type { Metadata } from 'next';
import { Inter } from 'next/font/google';
import 'bootstrap/dist/css/bootstrap.min.css';
import 'bootstrap-icons/font/bootstrap-icons.css';
import '@/styles/tokens.css';
import { AppProviders } from '@/components/providers/AppProviders';
import { BootstrapClientLoader } from '@/components/providers/BootstrapClientLoader';

const inter = Inter({ subsets: ['latin'], variable: '--font-inter' });

export const metadata: Metadata = {
  title: 'ModForge — Oyun Mod Platformu',
  description: 'Çoklu oyun destekli, güvenli ve hızlı mod keşif, koleksiyon ve nxm:// yöneticisi platformu.',
};

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="tr" data-bs-theme="dark" className={inter.variable}>
      <body className="mf-canvas" style={{ fontFamily: 'var(--font-inter), system-ui, sans-serif' }}>
        <AppProviders>
          <BootstrapClientLoader />
          {children}
        </AppProviders>
      </body>
    </html>
  );
}
