import { initializeApp, getApps, FirebaseApp } from 'firebase/app';
import { getMessaging, getToken, onMessage, Messaging } from 'firebase/messaging';
import { getAnalytics, Analytics } from 'firebase/analytics';
import { Capacitor } from '@capacitor/core';

// Firebase configuration for web app
// For Firebase JS SDK v7.20.0 and later, measurementId is optional.
// BUG-06: prefer VITE_FIREBASE_* / runtime APP_CONFIG overrides; keep built-in defaults so push keeps working.
const firebaseConfig = {
  apiKey:
    (typeof import.meta !== "undefined" && import.meta.env?.VITE_FIREBASE_API_KEY) ||
    (typeof window !== "undefined" && (window as any).APP_CONFIG?.firebaseApiKey) ||
    "AIzaSyD2MwVwLi7u100omxM6WkCc3as9awOUuPg",
  authDomain:
    (typeof import.meta !== "undefined" && import.meta.env?.VITE_FIREBASE_AUTH_DOMAIN) ||
    "appointza-a0d00.firebaseapp.com",
  projectId:
    (typeof import.meta !== "undefined" && import.meta.env?.VITE_FIREBASE_PROJECT_ID) ||
    "appointza-a0d00",
  storageBucket:
    (typeof import.meta !== "undefined" && import.meta.env?.VITE_FIREBASE_STORAGE_BUCKET) ||
    "appointza-a0d00.firebasestorage.app",
  messagingSenderId:
    (typeof import.meta !== "undefined" && import.meta.env?.VITE_FIREBASE_MESSAGING_SENDER_ID) ||
    "1029193730608",
  appId:
    (typeof import.meta !== "undefined" && import.meta.env?.VITE_FIREBASE_APP_ID) ||
    "1:1029193730608:web:a536c6ea39532d72a7bbf5",
  measurementId:
    (typeof import.meta !== "undefined" && import.meta.env?.VITE_FIREBASE_MEASUREMENT_ID) ||
    "G-DRDMBJ8N7F"
};

// VAPID key for web push notifications
// This key is used to authenticate web push notification requests
// Get from: Firebase Console > Project Settings > Cloud Messaging > Web Push certificates
// The key should be ~87 characters long (base64url encoded)
// You can also set it via environment variable: VITE_VAPID_PUBLIC_KEY
const VAPID_KEY =
  (typeof window !== "undefined" && (window as any).APP_CONFIG?.vapidKey) ||
  import.meta.env.VITE_VAPID_PUBLIC_KEY ||
  "BG6qfOt_h6ujiW_J14D57NDN_B-O2MS5WN-lq6C-d6ZpjJLYUnkBslIonPEnd55Ds-29ph9kU1IZisxaW-IMDBo";

let app: FirebaseApp | null = null;
let messaging: Messaging | null = null;
let analytics: Analytics | null = null;

// Initialize Firebase
export const initializeFirebase = (): FirebaseApp | null => {
  try {
    if (getApps().length === 0) {
      app = initializeApp(firebaseConfig);
      console.log('✅ Firebase initialized successfully');
    } else {
      app = getApps()[0];
    }

    // Initialize analytics only for web platform
    if (!Capacitor.isNativePlatform() && !analytics && app) {
      try {
        analytics = getAnalytics(app);
        console.log('✅ Firebase Analytics initialized for web');
      } catch (error) {
        console.warn('⚠️ Firebase Analytics not available:', error);
      }
    }

    // Initialize messaging only for web platform (even if another caller initialized the app first)
    if (!Capacitor.isNativePlatform() && 'serviceWorker' in navigator && !messaging && app) {
      try {
        messaging = getMessaging(app);
        console.log('✅ Firebase Messaging initialized for web');
      } catch (error) {
        console.warn('⚠️ Firebase Messaging not available:', error);
      }
    }

    return app;
  } catch (error) {
    console.error('❌ Firebase initialization failed:', error);
    return null;
  }
};

// Get Firebase app instance
export const getFirebaseApp = (): FirebaseApp | null => {
  if (!app) {
    return initializeFirebase();
  }
  return app;
};

// Get messaging instance (web only)
export const getFirebaseMessaging = (): Messaging | null => {
  if (Capacitor.isNativePlatform()) {
    return null; // Native platforms use Capacitor Push Notifications
  }
  return messaging;
};

// Get analytics instance (web only)
export const getFirebaseAnalytics = (): Analytics | null => {
  if (Capacitor.isNativePlatform()) {
    return null; // Native platforms use native analytics
  }
  return analytics;
};

// Get VAPID key
export const getVapidKey = (): string => {
  return VAPID_KEY;
};

export default app;

