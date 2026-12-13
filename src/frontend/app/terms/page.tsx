import { InformationPage } from "../../components/information-page";
export const metadata = { title: "Terms of service — draft", robots: { index: false, follow: false } };
export default function TermsPage() { return <InformationPage eyebrow="Draft — legal review required" title="Terms of service">
  <p>This page is a draft template and must be reviewed and completed by qualified legal counsel before public launch.</p>
  <h2>Use of the platform</h2><p>Users should provide accurate information, respect others and publish only material they have permission to share.</p>
  <h2>Professional information</h2><p>Email confirmation does not establish professional qualifications. Users should independently assess a professional or company before engaging them.</p>
  <h2>Further information required</h2><p>The final terms must address ownership, permitted use, moderation, account termination, liability, disputes and other applicable requirements.</p>
</InformationPage>; }
