import { LocationDetail } from '../services/location.service';

/** Get current location from localStorage. */
export const getCurrentLocationFromStorage = (): LocationDetail | null => {
  if (typeof window === 'undefined') return null;

  try {
    const stored = localStorage.getItem('current_location_details');
    return stored ? JSON.parse(stored) : null;
  } catch (error) {
    console.error('Error reading location from localStorage:', error);
    return null;
  }
};

/** Get location display name. */
export const getLocationDisplayName = (location: LocationDetail | null): string => {
  if (!location) return 'No Location';
  return `${location.name}${location.city ? `, ${location.city}` : ''}`;
};
