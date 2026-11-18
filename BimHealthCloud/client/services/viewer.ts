/** The APS Viewer: loads Autodesk's script once, then shows a translated model and reads its Revit id mapping. */
import { VIEWER_VERSION, type ViewerToken } from '../../shared/viewer.ts';

// The Viewer is a global script from Autodesk's CDN, not an npm package; only what we call is typed.
declare global {
  interface Window {
    Autodesk?: any;
  }
}

const CDN = `https://developer.api.autodesk.com/modelderivative/v2/viewers/${VIEWER_VERSION}`;
let ready: Promise<any> | null = null;

/** Loads the script and runs Autodesk's Initializer, once per page (a second Initializer breaks loading). */
function initialize(getToken: () => Promise<ViewerToken>): Promise<any> {
  ready ??= new Promise<void>((resolve, reject) => {
    const css = document.createElement('link');
    css.rel = 'stylesheet';
    css.href = `${CDN}/style.min.css`;
    document.head.appendChild(css);
    const script = document.createElement('script');
    script.src = `${CDN}/viewer3D.min.js`;
    script.onload = () => resolve();
    script.onerror = () => reject(new Error('The APS Viewer script could not be loaded.'));
    document.head.appendChild(script);
  }).then(
    () =>
      new Promise<any>((resolve) => {
        const Autodesk = window.Autodesk;
        Autodesk.Viewing.Initializer(
          {
            env: 'AutodeskProduction2',
            api: 'streamingV2',
            getAccessToken: (done: (token: string, seconds: number) => void) =>
              getToken().then((t) => done(t.accessToken, t.expiresInSeconds)),
          },
          () => resolve(Autodesk),
        );
      }),
  );
  return ready;
}

export interface ShownModel {
  /** Revit UniqueId → Viewer dbId (the Viewer's external id mapping). */
  externalIds: Record<string, number>;
}

/**
 * Shows the model in `container`. Aborting `signal` (the panel unmounted) shuts this Viewer down at once,
 * even mid-load, so a remount never shares the container with a half-started Viewer.
 */
export async function showModel(
  container: HTMLElement,
  urn: string,
  getToken: () => Promise<ViewerToken>,
  signal: AbortSignal,
): Promise<ShownModel> {
  const Autodesk = await initialize(getToken);
  signal.throwIfAborted();
  const viewer = new Autodesk.Viewing.GuiViewer3D(container);
  viewer.start();
  signal.addEventListener('abort', () => viewer.finish(), { once: true });

  const doc = await new Promise<any>((resolve, reject) =>
    Autodesk.Viewing.Document.load(`urn:${urn}`, resolve, (code: number, message: string) =>
      reject(new Error(`The model could not be loaded (${code}: ${message}).`))),
  );
  signal.throwIfAborted();
  const model = await viewer.loadDocumentNode(doc, doc.getRoot().getDefaultGeometry());
  signal.throwIfAborted();
  const externalIds = await new Promise<Record<string, number>>((resolve, reject) =>
    model.getExternalIdMapping(resolve, () => reject(new Error('The id mapping could not be read.'))),
  );
  return { externalIds };
}
