
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { Organisation, OrganisationSelectReq } from '@/models/organisation.model';
import { OrganisationService } from '@/services/organisation.service';
import { useToast } from '@/hooks/use-toast';

export const useOrganizations = () => {
  const { toast } = useToast();
  const queryClient = useQueryClient();

  const {
    data: organizations,
    isLoading,
    error,
    refetch
  } = useQuery({
    queryKey: ['organizations'],
    queryFn: async () => {
      return (await new OrganisationService().select(new OrganisationSelectReq())) ?? [];
    },
  });

  const getOrganizationQuery = (id: number) => {
    return useQuery({
      queryKey: ['organization', id],
      queryFn: async () => {
        const req = new OrganisationSelectReq();
        req.id = id;
        const rows = await new OrganisationService().select(req);
        return rows?.find((o) => o.id === id) ?? rows?.[0] ?? null;
      },
      enabled: !!id,
    });
  };

  const updateOrganizationMutation = useMutation({
    mutationFn: async (organizationData: Organisation) => {
      // Mock organization update since API services are removed
      console.log('Updating organization:', organizationData);
      return organizationData;
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['organizations'] });
      queryClient.invalidateQueries({ queryKey: ['organization'] });
      toast({
        title: "Organization Updated",
        description: "Organization details have been updated successfully.",
      });
    },
    onError: (error) => {
      toast({
        title: "Update Failed",
        description: "Failed to update organization. Please try again.",
        variant: "destructive",
      });
      console.error('Update organization error:', error);
    },
  });

  return {
    organizations: organizations || [],
    isLoading,
    error,
    refetch,
    getOrganizationQuery,
    updateOrganization: updateOrganizationMutation.mutate,
    isUpdating: updateOrganizationMutation.isPending,
  };
};
