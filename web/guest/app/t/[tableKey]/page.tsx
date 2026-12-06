import { notFound } from "next/navigation";
import { getTableMenu } from "@khaidai/api-client";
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

  if (menu.kind !== "ok") {
    throw new Error(`The Menu for Table ${tableKey} failed to load (${menu.kind}).`);
  }

  return <TableOrdering tableKey={tableKey} menu={menu.value} />;
}
