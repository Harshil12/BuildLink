import type { Metadata } from "next";
import { Manrope, Source_Serif_4 } from "next/font/google";
import "./globals.css";

const manrope = Manrope({ subsets: ["latin"], variable: "--font-sans" });
const serif = Source_Serif_4({ subsets: ["latin"], variable: "--font-serif" });

export const metadata: Metadata = {
  title: {
    default: "BuildLink — AEC professionals, studios & opportunities",
    template: "%s | BuildLink",
  },
  description: "Connecting the people who design, engineer and build.",
  metadataBase: new URL("https://buildlink.example"),
};

export default function RootLayout({ children }: Readonly<{ children: React.ReactNode }>) {
  return (
    <html lang="en">
      <body className={manrope.variable + " " + serif.variable}>{children}</body>
    </html>
  );
}
