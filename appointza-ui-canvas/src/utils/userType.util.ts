import { UsersContext } from '../models/users.model';
import type { AuthUser } from '@/contexts/auth-context';

/** Accepts either the stored login context or the AuthContext user. */
type UserTypeInput =
  | (Partial<UsersContext> & { isStaff?: boolean; locationid?: number })
  | AuthUser
  | null;

export class UserTypeUtil {
  // Staff: has only locationid (no organisationid)
  static isStaff(userContext: UserTypeInput): boolean {
    return userContext?.isStaff === true && 
           (userContext?.organisationlocationid ?? (userContext && 'locationid' in userContext ? userContext.locationid : 0) ?? 0) > 0 && 
           (userContext?.organisationid ?? 0) === 0;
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
