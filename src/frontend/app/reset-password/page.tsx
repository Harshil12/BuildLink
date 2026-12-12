import { RecoveryForm } from "../../components/recovery-form";
export const metadata = { title: "Reset password", robots: { index: false, follow: false } };
export default function ResetPasswordPage() { return <RecoveryForm mode="reset" />; }
