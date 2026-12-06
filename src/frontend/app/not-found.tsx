import Link from "next/link";

export default function NotFound() {
  return (
    <main className="simple-page">
      <p className="eyebrow">404</p>
      <h1>That drawing isn’t on the board.</h1>
      <p>Try returning to the BuildLink home page to continue your search.</p>
      <Link className="button button-primary" href="/">Return home</Link>
    </main>
  );
}
