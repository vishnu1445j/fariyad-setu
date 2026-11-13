"use client";

// Photos and voice notes are protected: the request needs the officer's token, which an
// <img> or <audio> tag cannot send. So the file is fetched with it and shown from memory.

import { useEffect, useState } from "react";
import { fetchObjectUrl } from "@/lib/api";
import type { Attachment } from "@/lib/types";

function useObjectUrl(path: string) {
  const [url, setUrl] = useState<string | null>(null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    let current: string | null = null;
    let cancelled = false;
    fetchObjectUrl(path)
      .then((u) => {
        if (cancelled) { URL.revokeObjectURL(u); return; }
        current = u;
        setUrl(u);
      })
      .catch(() => !cancelled && setFailed(true));
    return () => {
      cancelled = true;
      if (current) URL.revokeObjectURL(current);
    };
  }, [path]);

  return { url, failed };
}

export function AttachmentView({ attachment }: { attachment: Attachment }) {
  const { url, failed } = useObjectUrl(`/api/attachments/${attachment.id}`);

  if (failed) return <p className="text-sm text-red-700">⚠ {attachment.fileName}</p>;
  if (!url) return <div className="h-24 w-32 animate-pulse rounded-md bg-slate-200" />;

  if (attachment.kind === "Audio") {
    return <audio controls src={url} className="w-full max-w-md" preload="metadata" />;
  }
  return (
    <a href={url} target="_blank" rel="noreferrer" className="block">
      {/* eslint-disable-next-line @next/next/no-img-element -- an object URL, not a static asset */}
      <img src={url} alt={attachment.fileName} className="h-32 w-auto rounded-md object-cover ring-1 ring-slate-200" />
    </a>
  );
}
