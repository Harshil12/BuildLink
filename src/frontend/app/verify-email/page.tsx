import { AccountForm } from "../../components/account-form";
export const metadata = { title: "Confirm email", robots: { index: false, follow: false } };
export default function VerifyEmailPage() { return <AccountForm mode="verify" />; }
