import { notFound } from "next/navigation";
import { getTableMenu, isOpeningSoon } from "@khaidai/api-client";
import { OpeningSoon } from "../../menu/OpeningSoon";
import { TableOrdering } from "./TableOrdering";

const api = process.env.KHAIDAI_API_URL ?? "http://localhost:5080";

type TablePageProps = {
  params: Promise<{ tableKey: string }>;
};

// Server-rendered: the phone gets the Menu as real HTML in the first response (ADR 0003).
export default async function TablePage({ params }: TablePageProps) {
  const { tableKey } = await params;

  const menu = await getTableMenu(tableKey, { baseUrl: api });
  if (menu.kind === "notFound") {
    notFound();
  }

  // A Manager deleted the Table, so its QR code no longer works.
  if (menu.kind === "rejected" && menu.status === 410) {
    return <TableGone />;
  }

  // The Restaurant hasn't gone live, or Khaidai Admin has taken it offline.
  if (isOpeningSoon(menu)) {
    return <OpeningSoon />;
  }

  if (menu.kind !== "ok") {
    throw new Error(`The Menu for Table ${tableKey} failed to load (${menu.kind}).`);
  }

  return <TableOrdering tableKey={tableKey} menu={menu.value} />;
}

function TableGone() {
  return (
    <main className="gone">
      <h1>This table no longer exists</h1>
      <p>Please ask Staff for help.</p>
      <h1 lang="bn">এই টেবিলটি আর নেই</h1>
      <p lang="bn">অনুগ্রহ করে স্টাফের সাহায্য নিন।</p>
    </main>
  );
}
