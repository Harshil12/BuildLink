import { AccountForm } from "../../components/account-form";
export const metadata = { title: "Sign in", robots: { index: false, follow: false } };
export default function LoginPage() { return <AccountForm mode="login" />; }
