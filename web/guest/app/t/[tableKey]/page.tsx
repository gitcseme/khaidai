import { notFound } from "next/navigation";
import { tableMenuPath, type TableMenu } from "@khaidai/api-client";
import { TableOrdering } from "./TableOrdering";

const api = process.env.KHAIDAI_API_URL ?? "http://localhost:5080";

type TablePageProps = {
  params: Promise<{ tableKey: string }>;
};

// Server-rendered: the phone gets the Menu as real HTML in the first response (ADR 0003).
export default async function TablePage({ params }: TablePageProps) {
  const { tableKey } = await params;

  const response = await fetch(`${api}${tableMenuPath(tableKey)}`, { cache: "no-store" });
  if (response.status === 404) {
    notFound();
  }

  if (!response.ok) {
    throw new Error(`The Menu for Table ${tableKey} failed to load (${response.status}).`);
  }

  const menu = (await response.json()) as TableMenu;

  return <TableOrdering tableKey={tableKey} menu={menu} />;
}
