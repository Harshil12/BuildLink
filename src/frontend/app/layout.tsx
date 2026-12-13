import type { Metadata, Viewport } from "next";
import "./globals.css";
import { siteOrigin } from "../lib/site";
import { MobileBottomNavigation } from "../components/mobile-bottom-navigation";
import { FormValidationBoundary } from "../components/form-validation-boundary";

export const metadata: Metadata = {
  title: {
    default: "BuildLink — AEC professionals, studios & opportunities",
    template: "%s | BuildLink",
  },
  description: "Connecting the people who design, engineer and build.",
  ...(siteOrigin() ? { metadataBase: new URL(siteOrigin()!) } : {}),
};
export const viewport: Viewport = { width: "device-width", initialScale: 1, viewportFit: "cover", themeColor: "#f8f8f3" };

export default function RootLayout({ children }: Readonly<{ children: React.ReactNode }>) {
  return (
    <html lang="en">
      <body><FormValidationBoundary>{children}</FormValidationBoundary><MobileBottomNavigation /></body>
    </html>
  );
}
