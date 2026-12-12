/**
 * What a Table's QR code and a public link show while the Restaurant hasn't gone live, or Khaidai Admin has taken it
 * offline: in both languages, since the Guest hasn't picked one yet.
 */
export function OpeningSoon() {
  return (
    <main className="gone">
      <h1>Opening soon</h1>
      <p>This Restaurant isn&apos;t taking Guests on Khaidai yet. Please check again later.</p>
      <h1 lang="bn">শীঘ্রই খুলছে</h1>
      <p lang="bn">এই রেস্টুরেন্ট এখনো খাইদাইতে অতিথি নিচ্ছে না। পরে আবার দেখুন।</p>
    </main>
  );
}
