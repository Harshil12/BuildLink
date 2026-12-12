import { InformationPage } from "../../components/information-page";
export const metadata = { title: "Privacy policy — draft", robots: { index: false, follow: false } };
export default function PrivacyPage() { return <InformationPage eyebrow="Draft — legal review required" title="Privacy policy">
  <p>This page is a draft template and must be reviewed and completed by qualified legal counsel before public launch.</p>
  <h2>Information handled</h2><p>BuildLink may handle account details, profile information, portfolio content, applications and enquiries submitted by users.</p>
  <h2>Visibility</h2><p>Published professional and company information can be viewed publicly. Enquiries and account information are intended for authorized parties.</p>
  <h2>Further information required</h2><p>The final policy must identify the data controller, contact details, purposes, retention periods, user rights, service providers, security practices and applicable legal requirements.</p>
</InformationPage>; }
