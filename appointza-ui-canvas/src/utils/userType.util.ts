import { UsersContext } from '../models/users.model';
import type { AuthUser } from '@/contexts/auth-context';

/** Accepts either the stored login context or the AuthContext user. */
type UserTypeInput =
  | (Partial<UsersContext> & {
      isStaff?: boolean | null;
      locationid?: number | null;
    })
  | {
      organisationid?: number | null;
      organisationlocationid?: number | null;
      locationid?: number | null;
      isStaff?: boolean | null;
    }
  | AuthUser
  | null
  | undefined;

/**
 * organisationid > 0: owner with full access, even if a location ID is also present.
 * Otherwise staff when flagged as staff or when only a location ID is present.
 * Neither: normal customer.
 */
export function isStaffUser(userContext: UserTypeInput): boolean {
  if (!userContext) return false;
  const orgId = Number(userContext.organisationid) || 0;
  if (orgId > 0) return false;
  if (userContext.isStaff === true) return true;
  const c = userContext as {
    organisationlocationid?: number | null;
    locationid?: number | null;
  };
  const locationId = Number(c.organisationlocationid) || Number(c.locationid) || 0;
  return orgId === 0 && locationId > 0;
}

export class UserTypeUtil {
  // Staff: flagged as staff or has only a location ID; never an owner.
  static isStaff(userContext: UserTypeInput): boolean {
    return isStaffUser(userContext);
  }

  // Normal: has neither organisationid nor locationid
  static isNormalUser(userContext: UsersContext | null): boolean {
    return (userContext?.organisationid ?? 0) === 0 && 
           (userContext?.organisationlocationid ?? 0) === 0;
  }

  // Organization: has organisationid > 0
  static isOrganizationUser(userContext: UsersContext | null): boolean {
    return (userContext?.organisationid ?? 0) > 0;
  }

  static getUserType(userContext: UsersContext | null): string {
    if (!userContext) return 'Unknown';
    
    if (this.isStaff(userContext)) {
      return 'Staff Member';
    } else if (this.isOrganizationUser(userContext)) {
      return 'Organization User';
    } else {
      return 'Normal User';
    }
  }

  static shouldShowOrganizationFeatures(userContext: UsersContext | null): boolean {
    return this.isOrganizationUser(userContext);
  }

  static shouldShowStaffFeatures(userContext: UsersContext | null): boolean {
    return this.isStaff(userContext) || this.isOrganizationUser(userContext);
  }

  static hasLocationAccess(userContext: UsersContext | null): boolean {
    return (userContext?.organisationlocationid ?? 0) > 0;
  }

  static hasOrganizationAccess(userContext: UsersContext | null): boolean {
    return (userContext?.organisationid ?? 0) > 0;
  }

  static getDetailedUserType(userContext: UsersContext | null): string {
    if (!userContext) return 'Unknown';
    
    if (this.isStaff(userContext)) {
      return `Staff Member (Location: ${userContext.organisationlocationname || 'Unknown'})`;
    } else if (this.isOrganizationUser(userContext)) {
      const locationInfo = this.hasLocationAccess(userContext) 
        ? ` - Location: ${userContext.organisationlocationname || 'Unknown'}`
        : ' - No specific location';
      return `Organization User (${userContext.organisationname || 'Unknown'}${locationInfo})`;
    } else {
      return 'Normal User';
    }
  }
}
