import type { FirebaseOptions } from 'firebase/app';

/**
 * Firebase web-app config (Firebase console → Project settings → Your apps → Web app).
 * These values are public by design (they ship to every browser); access is
 * controlled by the database rules in database.rules.json.
 * Leave null to run without Firebase (claude.ai version / offline).
 */
export const FIREBASE_CONFIG: FirebaseOptions | null = null;
