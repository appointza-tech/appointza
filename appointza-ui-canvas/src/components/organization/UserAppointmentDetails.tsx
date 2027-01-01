
import { useState, useEffect, useMemo } from "react";
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
} from "@/components/ui/sheet";
import { Button } from "@/components/ui/button";

import { Badge } from "@/components/ui/badge";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Separator } from "@/components/ui/separator";
import { Calendar, CalendarClock, Clock, User, IndianRupee } from "lucide-react";
import { format } from "date-fns";
import { useNavigate } from "react-router-dom";
import { useToast } from "@/hooks/use-toast";
import { canRescheduleAppointmentStatus } from "@/utils/walkInBooking.util";
import { BookedAppoinmentRes, TaskItem, FileItem } from "@/models/appoinment.model";
import { AppoinmentService } from "@/services/appoinment.service";
import { FilesService } from "@/services/files.service";
import { ReferenceValueService } from "@/services/referencevalue.service";

import { ReferenceValue, ReferenceValueSelectReq } from "@/models/referencevalue.model";
import { sortReferenceValuesByDisplayOrder } from "@/utils/referencevalue.util";
import { Files, FilesSelectReq } from "@/models/files.model";
import { useAuth } from "@/contexts/AuthContext";
import FileViewer from "@/components/common/FileViewer";
import { useIsMobile } from "@/hooks/use-mobile";
import { cn } from "@/lib/utils";
import { getAppointmentStatusPresentation, normalizeAppointmentStatusCode } from "@/utils/appointmentStatus.util";
import { formatAppointmentTime } from "@/utils/appointmentTime.util";

interface UserAppointmentDetailsProps {
  appointment: BookedAppoinmentRes;
  isOpen: boolean;
  onClose: () => void;
  onAppointmentUpdate?: (updatedAppointment: BookedAppoinmentRes) => void;
  onRefresh?: () => void;
}

const UserAppointmentDetails = ({ appointment, isOpen, onClose }: UserAppointmentDetailsProps) => {
  const { toast } = useToast();
  const navigate = useNavigate();
  const { user } = useAuth();
  const isMobile = useIsMobile();
  const [notes, setNotes] = useState(appointment.notes || "");
  const [tasks, setTasks] = useState<ReferenceValue[]>([]);
  const [files, setFiles] = useState<Files[]>([]);
  const [newTask, setNewTask] = useState("");
  const [isLoadingTasks, setIsLoadingTasks] = useState(false);
  const [isLoadingFiles, setIsLoadingFiles] = useState(false);
  const [isSavingNotes, setIsSavingNotes] = useState(false);
  const [isSavingTask, setIsSavingTask] = useState(false);
  const [isUploadingFile, setIsUploadingFile] = useState(false);
  const [isSavingFiles, setIsSavingFiles] = useState(false);
  const [isSavingTasks, setIsSavingTasks] = useState(false);
  const [appointmentTaskReferenceTypeId, setAppointmentTaskReferenceTypeId] = useState<number | null>(null);
  const [localTaskValues, setLocalTaskValues] = useState<{[key: number]: any}>({});
  const [currentAppointment, setCurrentAppointment] = useState<BookedAppoinmentRes>(appointment);
  const [selectedFile, setSelectedFile] = useState<FileItem | null>(null);
  const [isFileViewerOpen, setIsFileViewerOpen] = useState(false);

  // API services
  const appointmentService = useMemo(() => new AppoinmentService(), []);
  const filesService = useMemo(() => new FilesService(), []);
  const referenceValueService = useMemo(() => new ReferenceValueService(), []);

  // Update currentAppointment when appointment prop changes
  useEffect(() => {
    setCurrentAppointment(appointment);
  }, [appointment]);

  // Update notes when appointment changes
  useEffect(() => {
    console.log('Appointment notes updated:', appointment.notes);
    setNotes(appointment.notes || "");
  }, [appointment.notes]);

  // Load tasks and files when appointment changes
  useEffect(() => {
    if (appointment.id && isOpen) {
      loadAppointmentTaskReferenceType();
      loadTasks();
      loadFiles();
    }
  }, [appointment.id, isOpen]);

  // Load files when appointment.fileid changes
  useEffect(() => {
    if (appointment.fileid && appointment.fileid.files) {
      console.log('Appointment fileid changed, loading files:', appointment.fileid);
      loadFiles();
    }
  }, [appointment.fileid]);

  // Initialize local task values from appointment tasks
  useEffect(() => {
    if (appointment.tasklist && appointment.tasklist.tasks) {
      const initialValues: {[key: number]: any} = {};
      appointment.tasklist.tasks.forEach(task => {
        if (task.value !== undefined && task.value !== null) {
          initialValues[task.id] = task.value;
        }
      });
      setLocalTaskValues(initialValues);
    }
  }, [appointment.tasklist]);

  const loadAppointmentTaskReferenceType = async () => {
    try {
      // Use the hardcoded APPOINTMENTTASK ID = 4
      setAppointmentTaskReferenceTypeId(4);
    } catch (error) {
      console.error('Error setting appointment task reference type:', error);
      toast({
        title: "Error",
        description: "Failed to load appointment task reference type. Please try again.",
        variant: "destructive",
      });
    }
  };

  const loadTasks = async () => {
    setIsLoadingTasks(true);
    try {
      // Load tasks using APPOINTMENTTASK = 4 with organization filter
        const req = new ReferenceValueSelectReq();
      req.referencetypeid = 4; // APPOINTMENTTASK = 4
      req.organisationid = user?.organisationid || 1; // Include organization ID
      // Don't filter by parentid - get all tasks
        
      console.log('Loading tasks with referencetypeid:', req.referencetypeid, 'organisationid:', req.organisationid);
        
        const allTasksRaw = await referenceValueService.select(req);
      const allTasks = sortReferenceValuesByDisplayOrder(allTasksRaw || []);
      console.log('Loaded all tasks:', allTasks);
      
      if (allTasks && allTasks.length > 0) {
        // Automatically add all tasks to current tasks if not already present
        const updatedAppointment = { ...appointment };
        if (!updatedAppointment.tasklist) {
          updatedAppointment.tasklist = { tasks: [] };
        }
        if (!updatedAppointment.tasklist.tasks) {
          updatedAppointment.tasklist.tasks = [];
        }
        
        // Get existing task IDs
        const existingTaskIds = updatedAppointment.tasklist.tasks.map(task => task.id);
        
        // Add any new tasks that aren't already in the appointment
        let hasNewTasks = false;
        allTasks.forEach(task => {
          if (!existingTaskIds.includes(task.id)) {
            // Parse data type from notes
            const { datatype, description } = parseDataTypeFromNotes(task.notes || "");
            
            const taskItem: TaskItem = {
              id: task.id,
              taskname: task.displaytext,
              description,
              iscompleted: false,
              completedon: null,
              completedby: "",
              priority: 0,
              datatype: datatype || 'string',
              value: getDefaultValueForDataType(datatype || 'string'),
            };
            updatedAppointment.tasklist.tasks.push(taskItem);
            hasNewTasks = true;
          }
        });
        
        // Update the appointment if we added new tasks
        if (hasNewTasks) {
          console.log('Adding new tasks to appointment:', updatedAppointment.tasklist.tasks);
          await appointmentService.update(updatedAppointment);
        }
        
        // Set tasks to show all tasks (now all are in current tasks)
        setTasks(allTasks);
        
        console.log('All tasks added to current tasks:', updatedAppointment.tasklist.tasks);
      } else {
        setTasks([]);
      }
    } catch (error) {
      console.error('Error loading tasks:', error);
      toast({
        title: "Error",
        description: "Failed to load tasks. Please try again.",
        variant: "destructive",
      });
    } finally {
      setIsLoadingTasks(false);
    }
  };

  const loadFiles = async () => {
    setIsLoadingFiles(true);
    try {
      console.log('Loading files for appointment:', appointment.id);
      console.log('Appointment fileid:', appointment.fileid);
      
      // Load files from appointment.fileid.files
      if (appointment.fileid && appointment.fileid.files && appointment.fileid.files.length > 0) {
        console.log('Found files in appointment.fileid.files:', appointment.fileid.files);
        const fileIds = appointment.fileid.files.map(file => file.id);
        console.log('File IDs to load:', fileIds);
        
        const filePromises = fileIds.map(id => {
          const req = new FilesSelectReq();
          req.id = id;
          return filesService.select(req);
        });
        
        const fileResults = await Promise.all(filePromises);
        const allFiles = fileResults.flat().filter(file => file);
        console.log('Loaded files from server:', allFiles);
        setFiles(allFiles);
      } else {
        console.log('No files found in appointment.fileid.files');
        setFiles([]);
      }
    } catch (error) {
      console.error('Error loading files:', error);
      toast({
        title: "Error",
        description: "Failed to load files. Please try again.",
        variant: "destructive",
      });
    } finally {
      setIsLoadingFiles(false);
    }
  };

  const getTotalPrice = () => {
    if (appointment.attributes?.servicelist?.length > 0) {
      return appointment.attributes.servicelist.reduce((total, service) => total + service.serviceprice, 0);
    }
    return 0;
  };

  const getStatusBadge = () => {
    const presentation = getAppointmentStatusPresentation(
      currentAppointment.statuscode || appointment.statuscode,
    );
    return (
      <Badge className={cn(presentation.className, "hover:opacity-90")}>
        {presentation.label}
      </Badge>
    );
  };

  // Helper function to parse data type from task notes
  const getDefaultValueForDataType = (datatype: string): TaskItem["value"] => {
    switch (datatype.toLowerCase()) {
      case 'number':
      case 'integer':
      case 'decimal':
      case 'float':
        return 0;
      case 'boolean':
        return false;
      default:
        return '';
    }
  };

  const parseDataTypeFromNotes = (notes: string): { datatype: string; description: string } => {
    if (!notes) return { datatype: "string", description: "" };
    
    const lines = notes.split('\n');
    const dataTypeLine = lines.find(line => line.startsWith('Data Type:'));
    
    if (dataTypeLine) {
      const datatype = dataTypeLine.replace('Data Type:', '').trim();
      const description = lines.find(line => line.startsWith('Notes:'))?.replace('Notes:', '').trim() || 
                        lines.filter(line => !line.startsWith('Data Type:') && !line.startsWith('Notes:')).join('\n').trim();
      return { datatype, description };
    }
    
    return { datatype: "string", description: notes };
  };

  return (
    <Sheet open={isOpen} onOpenChange={(open) => !open && onClose()}>
      <SheetContent
        side={isMobile ? "bottom" : "right"}
        className={cn(
          "overflow-y-auto",
          isMobile
            ? "h-[88dvh] max-h-[88dvh] rounded-t-3xl p-4"
            : "h-dvh w-full p-6 sm:max-w-xl lg:max-w-2xl",
        )}
      >
        <SheetHeader>
          <SheetTitle className="flex items-center">
            <Calendar className="mr-2 h-5 w-5" />
            Appointment Details
          </SheetTitle>
          <SheetDescription>
            View appointment details
          </SheetDescription>
        </SheetHeader>

        <div className="space-y-6">
          {canRescheduleAppointmentStatus(currentAppointment.statuscode || appointment.statuscode) ? (
            <Button
              type="button"
              variant="outline"
              className="w-full"
              onClick={() => {
                const orgId = appointment.organizationid || 0;
                const locId = appointment.organisationlocationid || 0;
                if (!orgId || !locId || !appointment.id) {
                  toast({
                    title: "Cannot reschedule",
                    description: "Missing organisation or appointment details.",
                    variant: "destructive",
                  });
                  return;
                }
                onClose();
                navigate(`/book-appointment/${orgId}/${locId}?reschedule=${appointment.id}`);
              }}
            >
              <CalendarClock className="mr-2 h-4 w-4" />
              Reschedule appointment
            </Button>
          ) : null}

          {/* Appointment Overview */}
          <Card>
            <CardHeader>
              <CardTitle className="text-lg">Appointment Overview</CardTitle>
            </CardHeader>
            <CardContent className="space-y-4">
              <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                <div className="space-y-2">
                  <div className="flex items-center space-x-2">
                    <Calendar className="h-4 w-4 text-muted-foreground" />
                    <span className="font-medium">Date & Time</span>
                  </div>
                  <p className="text-sm">
                    {format(new Date(currentAppointment.appoinmentdate), "EEEE, MMMM do, yyyy")}
                  </p>
                  <p className="text-sm text-muted-foreground">
                    {(() => {
                      const fromLabel = formatAppointmentTime(currentAppointment.fromtime);
                      const toLabel = formatAppointmentTime(currentAppointment.totime);
                      if (fromLabel && toLabel) return `${fromLabel} – ${toLabel}`;
                      if (fromLabel) return fromLabel;
                      return format(new Date(currentAppointment.appoinmentdate), "h:mm a");
                    })()}
                  </p>
                </div>

                <div className="space-y-2">
                  <div className="flex items-center space-x-2">
                    <User className="h-4 w-4 text-muted-foreground" />
                    <span className="font-medium">Staff Member</span>
                  </div>
                  <p className="text-sm">{currentAppointment.staffname || "Not assigned"}</p>
                </div>

                <div className="space-y-2">
                  <div className="flex items-center space-x-2">
                    <IndianRupee className="h-4 w-4 text-muted-foreground" />
                    <span className="font-medium">Total Amount</span>
                  </div>
                  <p className="text-sm font-semibold">₹{getTotalPrice()}</p>
                  <div className="flex items-center space-x-2">
                    {currentAppointment.ispaid ? (
                      <Badge variant="default">Paid</Badge>
                    ) : normalizeAppointmentStatusCode(currentAppointment.statuscode) !== "CANCELLED" ? (
                      <Badge variant="secondary">Payment pending</Badge>
                    ) : null}
                    {getStatusBadge()}
                  </div>
                </div>

                <div className="space-y-2">
                  <div className="flex items-center space-x-2">
                    <Clock className="h-4 w-4 text-muted-foreground" />
                    <span className="font-medium">Duration</span>
                  </div>
                  <p className="text-sm">
                    {currentAppointment.attributes?.servicelist?.reduce((total, service) => total + service.servicetimetaken, 0) || 0} minutes
                  </p>
                </div>
              </div>

              <Separator />

              <div>
                <h4 className="font-medium mb-2">Services Provided</h4>
                <div className="space-y-2">
                  {currentAppointment.attributes?.servicelist?.map(service => (
                    <div key={service.id} className="flex justify-between items-center p-2 bg-gray-50 rounded">
                      <div>
                        <span className="font-medium">{service.servicename}</span>
                        <span className="text-muted-foreground ml-2">• {service.servicetimetaken}min</span>
                      </div>
                      <span className="font-semibold">₹{service.serviceprice}</span>
                    </div>
                  ))}
                </div>
              </div>
            </CardContent>
          </Card>
        </div>
      </SheetContent>
      
      {/* File Viewer Dialog */}
      {selectedFile && (
        <FileViewer
          file={selectedFile}
          isOpen={isFileViewerOpen}
          onClose={() => {
            setIsFileViewerOpen(false);
            setSelectedFile(null);
          }}
        />
      )}
    </Sheet>
  );
};

export default UserAppointmentDetails;
