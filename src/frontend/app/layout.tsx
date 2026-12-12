import type { Metadata } from "next";
import "./globals.css";
import { siteOrigin } from "../lib/site";

export const metadata: Metadata = {
  title: {
    default: "BuildLink — AEC professionals, studios & opportunities",
    template: "%s | BuildLink",
  },
  description: "Connecting the people who design, engineer and build.",
  ...(siteOrigin() ? { metadataBase: new URL(siteOrigin()!) } : {}),
};

export default function RootLayout({ children }: Readonly<{ children: React.ReactNode }>) {
  return (
    <html lang="en">
      <body>{children}</body>
    </html>
  );
}
