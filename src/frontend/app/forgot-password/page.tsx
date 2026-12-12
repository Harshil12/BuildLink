import { RecoveryForm } from "../../components/recovery-form";
export const metadata = { title: "Forgot password", robots: { index: false, follow: false } };
export default function ForgotPasswordPage() { return <RecoveryForm mode="forgot" />; }
