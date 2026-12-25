import { notFound } from 'next/navigation';
import { Footer, Navbar } from '@/components/layout/SiteChrome';
import { getDictionary, isValidLocale } from '@/lib/i18n/dictionaries';

export default async function LocaleLayout({
  children,
  params,
}: {
  children: React.ReactNode;
  params: Promise<{ locale: string }>;
}) {
  const { locale } = await params;
  if (!isValidLocale(locale)) {
    notFound();
  }

  const dict = getDictionary(locale);

  return (
    <div className="d-flex flex-column min-vh-100">
      <Navbar locale={locale} dict={dict} />
      <main className="container py-4 flex-grow-1">{children}</main>
      <Footer locale={locale} dict={dict} />
    </div>
  );
}
