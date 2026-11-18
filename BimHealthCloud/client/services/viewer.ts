/**
 * The APS Viewer: loads Autodesk's script once, shows a translated model, reads its Revit id mapping, and
 * colors, isolates and fits elements for the dashboard.
 */
import type { Severity } from '../../shared/scanResult.ts';
import { VIEWER_VERSION, type ViewerToken } from '../../shared/viewer.ts';
import { hexToRgb, SEVERITIES, SEVERITY_STYLE, shownIds, type ColorPlan } from './dashboard.ts';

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

export interface ModelView {
  /** Revit UniqueId → Viewer dbId (the Viewer's external id mapping), only for elements drawn in the view. */
  externalIds: Record<string, number>;
  /** Colors elements by severity; severities not in `visible` stay uncolored (the legend's toggles). */
  color(plan: ColorPlan, visible: ReadonlySet<Severity>): void;
  /** Selects the element, isolates it (the rest is ghosted) and fits the view to it. */
  focus(dbId: number): void;
  /** Shows the whole model again. */
  showAll(): void;
  /** Called with the picked dbId (null when the selection is cleared); returns an unsubscribe. */
  onPick(listener: (dbId: number | null) => void): () => void;
  /** The parent node of a dbId (a click can hit a sub-node of a Revit element), or null at the root. */
  parentOf(dbId: number): number | null;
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
): Promise<ModelView> {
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
  // the instance tree (parents, for picks) is ready only once the object tree has loaded
  await viewer.waitForLoadDone?.({ propDb: true, geometry: false });
  signal.throwIfAborted();
  const allIds = await new Promise<Record<string, number>>((resolve, reject) =>
    model.getExternalIdMapping(resolve, () => reject(new Error('The id mapping could not be read.'))),
  );
  const tree = model.getInstanceTree?.();
  const externalIds = tree ? shownIds(allIds, (dbId) => {
    let fragments = 0;
    tree.enumNodeFragments(dbId, () => { fragments++; }, true);
    return fragments > 0;
  }) : allIds;
  const THREE = (window as any).THREE;

  return {
    externalIds,

    color(plan, visible) {
      viewer.clearThemingColors(model);
      for (const severity of SEVERITIES) {
        if (!visible.has(severity)) {
          continue;
        }
        const color = new THREE.Vector4(...hexToRgb(SEVERITY_STYLE[severity].color), 1);
        for (const dbId of plan.dbIds[severity]) {
          viewer.setThemingColor(dbId, color, model, true);
        }
      }
      viewer.impl.invalidate(true, true, true);
    },

    focus(dbId) {
      viewer.select([dbId], model);
      viewer.isolate([dbId], model);
      viewer.fitToView([dbId], model);
    },

    showAll() {
      viewer.clearSelection();
      viewer.isolate([], model);
      viewer.fitToView(undefined, model);
    },

    onPick(listener) {
      const handler = (event: { dbIdArray: number[] }) => listener(event.dbIdArray.length > 0 ? event.dbIdArray[0] : null);
      viewer.addEventListener(Autodesk.Viewing.SELECTION_CHANGED_EVENT, handler);
      return () => viewer.removeEventListener(Autodesk.Viewing.SELECTION_CHANGED_EVENT, handler);
    },

    parentOf(dbId) {
      const tree = model.getInstanceTree?.();
      if (!tree) {
        return null;
      }
      const parent = tree.getNodeParentId(dbId);
      return parent === undefined || parent === null || parent === tree.getRootId() || parent === dbId ? null : parent;
    },
  };
}
