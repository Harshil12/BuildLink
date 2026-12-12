import { ApplicationList } from "../../../components/application-list";
export const metadata = { title: "Your applications", robots: { index: false, follow: false } };
export default function ApplicationsPage() { return <ApplicationList />; }
