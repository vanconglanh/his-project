import type { Metadata } from "next";
import { Inter, JetBrains_Mono, Nunito, Roboto, Viga } from "next/font/google";
import { NextIntlClientProvider } from "next-intl";
import { getLocale, getMessages } from "next-intl/server";
import { ThemeProvider } from "next-themes";
import { Toaster } from "sonner";
import { TooltipProvider } from "@/components/ui/tooltip";
import { QueryProvider } from "@/components/providers/QueryProvider";
import "./globals.css";

// TODO Phase 2: chuyển sang self-host (frontend/public/fonts/) để tuân thủ PDPL VN
const inter = Inter({
  subsets: ["latin", "vietnamese"],
  weight: ["400", "500", "600", "700"],
  variable: "--font-inter",
  display: "swap",
});

const jetbrainsMono = JetBrains_Mono({
  subsets: ["latin"],
  weight: ["400", "600"],
  variable: "--font-jetbrains-mono",
  display: "swap",
});

// Màn Bệnh án (Figma DiaB): Roboto nội dung, Nunito tên bệnh nhân/tiêu đề, Viga giá trị số (không có dấu tiếng Việt)
const roboto = Roboto({ subsets: ["latin", "vietnamese"], weight: ["400", "500", "700"], variable: "--font-roboto", display: "swap", preload: false });
const nunito = Nunito({ subsets: ["latin", "vietnamese"], weight: ["800"], variable: "--font-nunito", display: "swap", preload: false });
const viga = Viga({ subsets: ["latin"], weight: ["400"], variable: "--font-viga", display: "swap", preload: false });

export const metadata: Metadata = {
  title: {
    default: "Pro-Diab HIS",
    template: "%s | Pro-Diab HIS",
  },
  description: "Hệ thống quản lý phòng khám đa khoa",
  manifest: "/manifest.json",
  icons: {
    icon: "/icons/icon-192x192.png",
    shortcut: "/favicon.ico",
    apple: "/apple-touch-icon.png",
  },
  themeColor: [
    { media: "(prefers-color-scheme: light)", color: "#ffffff" },
    { media: "(prefers-color-scheme: dark)", color: "#0f172a" },
  ],
  appleWebApp: {
    capable: true,
    statusBarStyle: "default",
    title: "Pro-Diab HIS",
  },
};

export default async function RootLayout({
  children,
}: {
  children: React.ReactNode;
}) {
  const locale = await getLocale();
  const messages = await getMessages();

  return (
    <html lang={locale} suppressHydrationWarning>
      <body className={`${inter.variable} ${jetbrainsMono.variable} ${roboto.variable} ${nunito.variable} ${viga.variable} font-sans antialiased`}>
        <ThemeProvider
          attribute="class"
          defaultTheme="system"
          enableSystem
          disableTransitionOnChange
        >
          <NextIntlClientProvider messages={messages} locale={locale}>
            <QueryProvider>
              <TooltipProvider>
                {children}
                <Toaster
                  position="top-right"
                  richColors
                  closeButton
                  duration={4000}
                />
              </TooltipProvider>
            </QueryProvider>
          </NextIntlClientProvider>
        </ThemeProvider>
      </body>
    </html>
  );
}
