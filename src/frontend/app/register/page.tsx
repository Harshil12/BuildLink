import { AccountForm } from "../../components/account-form";
export const metadata = { title: "Register", robots: { index: false, follow: false } };
export default function RegisterPage() { return <AccountForm mode="register" />; }
