import { UsersPermissionData } from '@/models/users.model';

/**
 * Staff permissions are a single boolean per area (`editandview*`).
 */
export class PrivilegeUtil {
  static hasViewAccess(permission: UsersPermissionData | null | undefined, permissionGroup: keyof UsersPermissionData): boolean {
    if (!permission) return false;
    return permission[permissionGroup] === true;
  }

  static hasManageAccess(permission: UsersPermissionData | null | undefined, permissionGroup: keyof UsersPermissionData): boolean {
    return this.hasViewAccess(permission, permissionGroup);
  }

  static hasAccess(permission: UsersPermissionData | null | undefined, permissionGroup: keyof UsersPermissionData): boolean {
    return this.hasViewAccess(permission, permissionGroup);
  }

  static getRequiredPermission(route: string): keyof UsersPermissionData | null {
    const routeMap: Record<string, keyof UsersPermissionData> = {
      '/organization/dashboard': 'editandviewDashboard',
      '/organization/appointments': 'editandviewAppointments',
      '/organization/services': 'editandviewCreateService',
      '/organization/timing': 'editandviewBusinessHours',
      '/organization/staff': 'editandviewStaffManagement',
      '/organization/clients': 'editandviewClients',
      '/organization/crm': 'editandviewClients',
      '/organization/social': 'editandviewSocial',
      '/organization/templates': 'editandviewTemplates',
      '/organization/template-builder': 'editandviewTemplates',
      '/organization/payment-settings': 'editandviewPaymentSettings',
    };

    if (routeMap[route]) {
      return routeMap[route];
    }

    for (const [mappedRoute, permission] of Object.entries(routeMap)) {
      if (route.startsWith(mappedRoute)) {
        return permission;
      }
    }

    return null;
  }

  static canAccessRoute(
    permission: UsersPermissionData | null | undefined,
    route: string,
    _requireManage: boolean = false
  ): boolean {
    if (!permission) {
      return false;
    }

    const requiredPermission = this.getRequiredPermission(route);
    if (!requiredPermission) {
      return true;
    }

    return this.hasAccess(permission, requiredPermission);
  }

  static hasDashboardAccess(permission: UsersPermissionData | null | undefined): boolean {
    return this.hasAccess(permission, 'editandviewDashboard');
  }

  static hasAppointmentAccess(permission: UsersPermissionData | null | undefined, _requireManage: boolean = false): boolean {
    return this.hasAccess(permission, 'editandviewAppointments');
  }

  static hasServiceAccess(permission: UsersPermissionData | null | undefined, _requireManage: boolean = false): boolean {
    return this.hasAccess(permission, 'editandviewCreateService');
  }

  static hasLocationAccess(permission: UsersPermissionData | null | undefined, _requireManage: boolean = false): boolean {
    return this.hasAccess(permission, 'editandviewLocationManagement');
  }

  static hasStaffManagementAccess(permission: UsersPermissionData | null | undefined, _requireManage: boolean = false): boolean {
    return this.hasAccess(permission, 'editandviewStaffManagement');
  }
}
