/**
 * Firebase backend for the stand-alone (public link) version of the game:
 * anonymous sign-in per device + Realtime Database for presence, races and data.
 * Loaded lazily so the claude.ai version never downloads it.
 */
import { FIREBASE_CONFIG } from './firebaseConfig';

export type Backend = 'claude' | 'firebase' | 'mock' | 'none';

export function backend(): Backend {
  if ((window as unknown as { claude?: { use?: unknown } }).claude?.use) return 'claude';
  if (FIREBASE_CONFIG) return 'firebase';
  if (import.meta.env.DEV) return 'mock';
  return 'none';
}

export interface Fb {
  uid: string;
  db: import('firebase/database').Database;
  m: typeof import('firebase/database');
}

let fbPromise: Promise<Fb | null> | null = null;

export function getFb(): Promise<Fb | null> {
  if (fbPromise) return fbPromise;
  fbPromise = (async () => {
    if (!FIREBASE_CONFIG) return null;
    const [{ initializeApp }, auth, m] = await Promise.all([import('firebase/app'), import('firebase/auth'), import('firebase/database')]);
    const app = initializeApp(FIREBASE_CONFIG);
    const a = auth.getAuth(app);
    await a.authStateReady();
    const user = a.currentUser ?? (await auth.signInAnonymously(a)).user;
    return { uid: user.uid, db: m.getDatabase(app), m };
  })().catch((e) => {
    console.warn('firebase unavailable', e);
    return null;
  });
  return fbPromise;
}

/** Firebase can't store undefined; strip it (and functions) via a JSON round-trip. */
export const clean = <T,>(v: T): T => JSON.parse(JSON.stringify(v ?? null));
