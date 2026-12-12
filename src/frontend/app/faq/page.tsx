import Link from "next/link";
import { InformationPage } from "../../components/information-page";
export const metadata = { title: "Frequently asked questions" };
export default function FaqPage() { return <InformationPage eyebrow="Help" title="Frequently asked questions">
  <h2>Who is BuildLink for?</h2><p>Professionals, studios, employers and clients working across the architecture, engineering and construction industry.</p>
  <h2>Where is BuildLink available?</h2><p>The initial focus is Mumbai, Maharashtra. The platform is still being developed.</p>
  <h2>Does email confirmation verify professional credentials?</h2><p>No. Email confirmation and professional credential review are separate processes. No external authority check is implied.</p>
  <h2>How do I create a profile?</h2><p>Create an account, confirm your email, sign in and open your professional profile from your <Link href="/account">account</Link>.</p>
</InformationPage>; }
