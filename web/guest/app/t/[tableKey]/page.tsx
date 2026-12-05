import { TableOrdering } from "./TableOrdering";

export default async function TablePage({ params }: { params: Promise<{ tableKey: string }> }) {
  const { tableKey } = await params;
  return <TableOrdering tableKey={tableKey} />;
}
