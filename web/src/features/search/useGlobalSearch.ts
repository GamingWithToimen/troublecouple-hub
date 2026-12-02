import { useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { TITLES } from "../../app/navigation";
import type { IconName } from "../../components/ui/Icon";
import { apiGet } from "../../lib/api/client";

export interface SearchResult {
  kind: string;
  icon: IconName;
  label: string;
  sub: string;
  link: string;
}

const MAX = 8;
const DEBOUNCE_MS = 200;

/** Pages are known here and show at once; the rest comes from the server, only ever for the text in the field now. */
export function useGlobalSearch(text: string) {
  const q = text.trim();
  const [asked, setAsked] = useState("");
  useEffect(() => {
    const timer = setTimeout(() => setAsked(q), DEBOUNCE_MS);
    return () => clearTimeout(timer);
  }, [q]);
  const server = useQuery({
    queryKey: ["search", asked],
    queryFn: ({ signal }) => apiGet<SearchResult[]>(`/api/search?q=${encodeURIComponent(asked)}`, signal),
    enabled: asked !== "",
    staleTime: 30_000,
  });
  const current = asked === q && q !== "";
  const pages: SearchResult[] =
    q === ""
      ? []
      : Object.entries(TITLES)
          .filter(([, label]) => label.toLowerCase().includes(q.toLowerCase()))
          .map(([path, label]) => ({ kind: "page", icon: "right", label, sub: "Page", link: `/${path}` }));
  return {
    q,
    results: [...pages, ...(current ? (server.data ?? []) : [])].slice(0, MAX),
    answered: current && !server.isPending,
    failed: current && server.isError,
  };
}
