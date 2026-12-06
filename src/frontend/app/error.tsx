"use client";

export default function ErrorPage({ reset }: Readonly<{ reset: () => void }>) {
  return (
    <main className="simple-page">
      <p className="eyebrow">Something went wrong</p>
      <h1>We couldn’t load this page.</h1>
      <p>Please try again. If it continues, return to the BuildLink home page.</p>
      <button className="button button-primary" onClick={reset}>Try again</button>
    </main>
  );
}
