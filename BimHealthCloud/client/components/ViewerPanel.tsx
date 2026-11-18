/** Shows one translated model in the APS Viewer and how many Revit elements it maps. */
import { useEffect, useRef, useState } from 'react';
import { getViewerToken } from '../services/api.ts';
import { showModel } from '../services/viewer.ts';

export function ViewerPanel({ urn }: { urn: string }) {
  const container = useRef<HTMLDivElement>(null);
  const [status, setStatus] = useState('Loading the model…');

  useEffect(() => {
    const stop = new AbortController();
    showModel(container.current!, urn, getViewerToken, stop.signal)
      .then((shown) => setStatus(`Model loaded · ${Object.keys(shown.externalIds).length.toLocaleString()} Revit elements mapped`))
      .catch((error: unknown) => {
        if (!stop.signal.aborted) {
          setStatus(String(error));
        }
      });
    return () => stop.abort();
  }, [urn]);

  return (
    <section className="viewer-panel">
      <p role="status">{status}</p>
      <div ref={container} className="viewer" />
    </section>
  );
}
