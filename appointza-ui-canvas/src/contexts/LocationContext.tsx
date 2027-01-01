import React, { createContext, ReactNode } from 'react';
import { useLocation } from '../hooks/useLocation';
import { LocationDetail } from '../services/location.service';

interface LocationContextType {
  currentLocation: LocationDetail | null;
  isLoading: boolean;
  error: string | null;
  isStaff: boolean;
  getLocationDisplayName: () => string;
  getFullAddress: () => string;
  initializeLocation: () => void;
  getCurrentLocation: () => LocationDetail | null;
  getLocationList: () => LocationDetail[];
  getLocationById: (locationId: number) => LocationDetail | null;
  updateLocation: (location: LocationDetail) => void;
  clearLocation: () => void;
}

const LocationContext = createContext<LocationContextType | undefined>(undefined);

interface LocationProviderProps {
  children: ReactNode;
}

export const LocationProvider: React.FC<LocationProviderProps> = ({ children }) => {
  const locationData = useLocation();

  return (
    <LocationContext.Provider value={locationData}>
      {children}
    </LocationContext.Provider>
  );
};
