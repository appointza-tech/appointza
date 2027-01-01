using appointza.Models;
using appointza.Utils;
using System.Data.Common;

namespace appointza.Services
{
    public class EnquiryService
    {
        IDbProvider dbprovider;
        IQueryBuilderProvider querybuilderprovider;
        RequestState requeststate;
        TenantAccessService tenantAccess;
        
        public EnquiryService(IDbProvider dbprovider, IQueryBuilderProvider querybuilderprovider, RequestState requeststate, TenantAccessService tenantAccess)
        {
            this.dbprovider = dbprovider;
            this.querybuilderprovider = querybuilderprovider;
            this.requeststate = requeststate;
            this.tenantAccess = tenantAccess;
        }

        private static string ReadString(DbDataReader reader, string column)
        {
            return reader[column] == DBNull.Value ? "" : reader[column].ToString();
        }

        private Enquiry MapEnquiry(DbDataReader reader)
        {
            Enquiry temp = new Enquiry();
            temp.id = reader["id"] == DBNull.Value ? 0 : Convert.ToInt64(reader["id"]);
            temp.name = ReadString(reader, "name");
            temp.email = ReadString(reader, "email");
            temp.mobile = ReadString(reader, "mobile");
            temp.message = ReadString(reader, "message");
            temp.organisation_id = reader["organisation_id"] == DBNull.Value ? 0 : Convert.ToInt64(reader["organisation_id"]);
            temp.created_by = reader["created_by"] == DBNull.Value ? 0 : Convert.ToInt64(reader["created_by"]);
            temp.notes = ReadString(reader, "notes");
            temp.status = string.IsNullOrEmpty(ReadString(reader, "status")) ? "new" : ReadString(reader, "status");
            temp.source = ReadString(reader, "source");
            temp.is_active = reader["is_active"] == DBNull.Value ? true : Convert.ToBoolean(reader["is_active"]);
            temp.ip_address = ReadString(reader, "ip_address");
            temp.created_at = reader["created_at"] == DBNull.Value ? Base.GetMinimumDate() : Convert.ToDateTime(reader["created_at"]);
            temp.updated_at = reader["updated_at"] == DBNull.Value ? Base.GetMinimumDate() : Convert.ToDateTime(reader["updated_at"]);
            temp.business_name = ReadString(reader, "business_name");
            temp.owner_name = ReadString(reader, "owner_name");
            temp.category = ReadString(reader, "category");
            temp.website = ReadString(reader, "website");
            temp.google_maps_link = ReadString(reader, "google_maps_link");
            temp.address = ReadString(reader, "address");
            temp.pin_code = ReadString(reader, "pin_code");
            temp.area = ReadString(reader, "area");
            temp.city = ReadString(reader, "city");
            temp.state = ReadString(reader, "state");
            temp.lead_type = ReadString(reader, "lead_type");
            temp.tags = ReadString(reader, "tags");
            if (EnquiryReaderHasColumn(reader, "user_id") && reader["user_id"] != DBNull.Value)
            {
                temp.user_id = Convert.ToInt64(reader["user_id"]);
            }
            return temp;
        }

        private static bool EnquiryReaderHasColumn(DbDataReader reader, string name)
        {
            for (var i = 0; i < reader.FieldCount; i++)
            {
                if (string.Equals(reader.GetName(i), name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public async Task<List<Enquiry>> Select(EnquirySelectReq req)
        {
            var scope = await tenantAccess.GetAsync();
            req ??= new EnquirySelectReq();
            scope.ApplyEnquiryRead(req);

            List<Enquiry> result = null;
            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                result = await this.SelectTransaction(db, req);
            }
            return result;
        }

        public async Task<List<Enquiry>> SelectTransaction(IDb db, EnquirySelectReq req)
        {
            List<Enquiry> result = new List<Enquiry>();
            var includeUserId = await EnquirySchemaFlags.HasUserIdColumnAsync(db);
            string query = includeUserId
                ? @"
                SELECT 
                    id, name, email, mobile, message, organisation_id, created_by, notes, 
                    status, source, is_active, ip_address, created_at, updated_at,
                    business_name, owner_name, category, website, google_maps_link,
                    address, pin_code, area, city, state, lead_type, tags, user_id
                FROM enquiries
            "
                : @"
                SELECT 
                    id, name, email, mobile, message, organisation_id, created_by, notes, 
                    status, source, is_active, ip_address, created_at, updated_at,
                    business_name, owner_name, category, website, google_maps_link,
                    address, pin_code, area, city, state, lead_type, tags
                FROM enquiries
            ";
            var queryBuilder = querybuilderprovider.GetQueryBuilder(query);
            
            if (req.id > 0)
            {
                queryBuilder.AddParameter("enquiries.id", "=", "id", req.id, DbTypes.Types.Long);
            }
            if (req.organisation_id > 0)
            {
                queryBuilder.AddParameter("enquiries.organisation_id", "=", "organisation_id", req.organisation_id, DbTypes.Types.Long);
            }
            if (!string.IsNullOrEmpty(req.status))
            {
                queryBuilder.AddParameter("enquiries.status", "=", "status", req.status, DbTypes.Types.String);
            }
            if (!string.IsNullOrEmpty(req.source))
            {
                queryBuilder.AddParameter("enquiries.source", "=", "source", req.source, DbTypes.Types.String);
            }
            if (req.is_active.HasValue)
            {
                queryBuilder.AddParameter("enquiries.is_active", "=", "is_active", req.is_active.Value, DbTypes.Types.Boolean);
            }

            queryBuilder.AddOrderBy(QueryBuilder.Order.DESC, "enquiries.created_at");
            var paging = ListPaging.Normalize(req.page, req.pageSize);
            queryBuilder.AddLimitOffset(paging.pageSize, paging.offset);
            var command = queryBuilder.GetCommand(db);
            using (DbDataReader reader = await db.Execute(command))
            {
                while (await reader.ReadAsync())
                {
                    result.Add(MapEnquiry(reader));
                }
            }
            return result;
        }

        public async Task<Enquiry> Insert(Enquiry enquiry)
        {
            enquiry ??= new Enquiry();
            enquiry.id = 0;

            var scope = await tenantAccess.GetAsync();
            if (scope.IsOrgOperator)
            {
                enquiry.organisation_id = scope.OrganisationId;
            }

            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                await this.InsertTransaction(db, enquiry);
            }
            return enquiry;
        }

        public async Task InsertTransaction(IDb db, Enquiry enquiry)
        {
            String query = @"
                INSERT INTO enquiries (
                    name, email, mobile, message, organisation_id, created_by, notes, 
                    status, source, is_active, ip_address, created_at, updated_at,
                    business_name, owner_name, category, website, google_maps_link,
                    address, pin_code, area, city, state, lead_type, tags
                )
                VALUES (
                    @name, @email, @mobile, @message, @organisation_id, @created_by, @notes,
                    @status, @source, @is_active, 
                    CASE WHEN @ip_address IS NULL OR @ip_address = '' THEN NULL ELSE CAST(@ip_address AS inet) END, 
                    @created_at, @updated_at,
                    @business_name, @owner_name, @category, @website, @google_maps_link,
                    @address, @pin_code, @area, @city, @state, @lead_type, @tags
                )
                RETURNING id;
            ";
            
            enquiry.is_active = true;
            if (string.IsNullOrEmpty(enquiry.status))
            {
                enquiry.status = "new";
            }
            enquiry.created_at = DateTime.UtcNow;
            if (enquiry.created_by == 0 && requeststate?.usercontext != null)
            {
                enquiry.created_by = requeststate.usercontext.id;
            }
            enquiry.updated_at = DateTime.UtcNow;

            using (DbCommand command = db.GetCommand(query))
            {
                BindEnquiryParams(db, command, enquiry, includeId: false);
                
                using (DbDataReader reader = await db.Execute(command))
                {
                    if (await reader.ReadAsync())
                    {
                        enquiry.id = reader["id"] == DBNull.Value ? 0 : Convert.ToInt64(reader["id"]);
                    }
                    else
                    {
                        throw new Exception("INSERT query did not return an ID. The insert may have failed.");
                    }
                }
                
                if (enquiry.id <= 0)
                {
                    throw new Exception($"INSERT completed but ID was not set. ID value: {enquiry.id}");
                }
            }
        }

        public async Task<Enquiry> Update(Enquiry enquiry)
        {
            var scope = await tenantAccess.GetAsync();
            scope.RequireOrgOperator();
            if (enquiry == null || enquiry.id <= 0)
            {
                throw new UnauthorizedAccessException("Unauthorized");
            }

            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                var existing = (await SelectTransaction(db, new EnquirySelectReq { id = enquiry.id, organisation_id = scope.OrganisationId })).FirstOrDefault();
                scope.RequireEnquiryAccess(existing?.organisation_id ?? 0);
                enquiry.organisation_id = scope.OrganisationId;
                await this.UpdateTransaction(db, enquiry);
            }
            return enquiry;
        }

        public async Task<bool> UpdateTransaction(IDb db, Enquiry enquiry)
        {
            bool result = false;
            String query = @"
                UPDATE enquiries
                SET 
                    name = @name,
                    email = @email,
                    mobile = @mobile,
                    message = @message,
                    notes = @notes,
                    status = @status,
                    source = @source,
                    is_active = @is_active,
                    updated_at = @updated_at,
                    business_name = @business_name,
                    owner_name = @owner_name,
                    category = @category,
                    website = @website,
                    google_maps_link = @google_maps_link,
                    address = @address,
                    pin_code = @pin_code,
                    area = @area,
                    city = @city,
                    state = @state,
                    lead_type = @lead_type,
                    tags = @tags
                WHERE id = @id
                  AND organisation_id = @organisation_id
            ";
            
            var queryBuilder = querybuilderprovider.GetQueryBuilder(query);
            queryBuilder.AddParameter("id", "=", "id", enquiry.id, DbTypes.Types.Long);
            var command = queryBuilder.GetCommand(db);
            
            enquiry.updated_at = DateTime.UtcNow;
            BindEnquiryParams(db, command, enquiry, includeId: true);

            if (await db.ExecuteNonQuery(command) > 0)
            {
                result = true;
            }
            return result;
        }

        private void BindEnquiryParams(IDb db, DbCommand command, Enquiry enquiry, bool includeId)
        {
            if (includeId)
            {
                db.AddParameter(command, "id", DbTypes.Types.Long).Value = enquiry.id;
            }
            db.AddParameter(command, "name", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.name) ? "" : enquiry.name;
            db.AddParameter(command, "email", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.email) ? (object)DBNull.Value : enquiry.email;
            db.AddParameter(command, "mobile", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.mobile) ? (object)DBNull.Value : enquiry.mobile;
            db.AddParameter(command, "message", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.message) ? (object)DBNull.Value : enquiry.message;
            if (!includeId)
            {
                db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = enquiry.organisation_id;
                db.AddParameter(command, "created_by", DbTypes.Types.Long).Value = enquiry.created_by == 0 ? (object)DBNull.Value : enquiry.created_by;
                db.AddParameter(command, "ip_address", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.ip_address) ? (object)DBNull.Value : enquiry.ip_address;
                db.AddParameter(command, "created_at", DbTypes.Types.DateTime).Value = enquiry.created_at;
            }
            db.AddParameter(command, "notes", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.notes) ? (object)DBNull.Value : enquiry.notes;
            db.AddParameter(command, "status", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.status) ? "new" : enquiry.status;
            db.AddParameter(command, "source", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.source) ? (object)DBNull.Value : enquiry.source;
            db.AddParameter(command, "is_active", DbTypes.Types.Boolean).Value = enquiry.is_active;
            db.AddParameter(command, "updated_at", DbTypes.Types.DateTime).Value = enquiry.updated_at;
            db.AddParameter(command, "business_name", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.business_name) ? (object)DBNull.Value : enquiry.business_name;
            db.AddParameter(command, "owner_name", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.owner_name) ? (object)DBNull.Value : enquiry.owner_name;
            db.AddParameter(command, "category", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.category) ? (object)DBNull.Value : enquiry.category;
            db.AddParameter(command, "website", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.website) ? (object)DBNull.Value : enquiry.website;
            db.AddParameter(command, "google_maps_link", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.google_maps_link) ? (object)DBNull.Value : enquiry.google_maps_link;
            db.AddParameter(command, "address", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.address) ? (object)DBNull.Value : enquiry.address;
            db.AddParameter(command, "pin_code", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.pin_code) ? (object)DBNull.Value : enquiry.pin_code;
            db.AddParameter(command, "area", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.area) ? (object)DBNull.Value : enquiry.area;
            db.AddParameter(command, "city", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.city) ? (object)DBNull.Value : enquiry.city;
            db.AddParameter(command, "state", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.state) ? (object)DBNull.Value : enquiry.state;
            db.AddParameter(command, "lead_type", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.lead_type) ? (object)DBNull.Value : enquiry.lead_type;
            db.AddParameter(command, "tags", DbTypes.Types.String).Value = string.IsNullOrEmpty(enquiry.tags) ? (object)DBNull.Value : enquiry.tags;
            if (includeId)
            {
                db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = enquiry.organisation_id;
            }
        }

        public async Task<bool> Delete(EnquiryDeleteReq enquiry)
        {
            var scope = await tenantAccess.GetAsync();
            scope.RequireOrgOperator();
            if (enquiry == null || enquiry.id <= 0)
            {
                throw new UnauthorizedAccessException("Unauthorized");
            }

            bool result = false;
            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                var existing = (await SelectTransaction(db, new EnquirySelectReq { id = enquiry.id, organisation_id = scope.OrganisationId })).FirstOrDefault();
                scope.RequireEnquiryAccess(existing?.organisation_id ?? 0);
                result = await this.DeleteTransaction(db, enquiry, scope.OrganisationId);
            }
            return result;
        }

        public async Task<bool> DeleteTransaction(IDb db, EnquiryDeleteReq enquiry, long organisationId = 0)
        {
            bool result = false;
            
            String query = organisationId > 0
                ? @"
                UPDATE enquiries
                SET is_active = false,
                    updated_at = @updated_at
                WHERE id = @id
                  AND organisation_id = @organisation_id
            "
                : @"
                UPDATE enquiries
                SET is_active = false,
                    updated_at = @updated_at
                WHERE id = @id
            ";
            
            using (DbCommand command = db.GetCommand(query))
            {
                db.AddParameter(command, "id", DbTypes.Types.Long).Value = enquiry.id;
                if (organisationId > 0)
                {
                    db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
                }
                db.AddParameter(command, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                
                if (await db.ExecuteNonQuery(command) > 0)
                {
                    result = true;
                }
            }
            
            return result;
        }

        public async Task<EnquiryBulkImportRes> BulkImport(EnquiryBulkImportReq request)
        {
            var scope = await tenantAccess.GetAsync();
            scope.RequireOrgOperator();
            request ??= new EnquiryBulkImportReq();
            request.organisation_id = scope.OrganisationId;

            EnquiryBulkImportRes response = new EnquiryBulkImportRes();
            List<Enquiry> items = request?.items ?? new List<Enquiry>();
            response.total = items.Count;
            string duplicateMode = string.Equals(request?.duplicate_mode, "update", StringComparison.OrdinalIgnoreCase)
                ? "update"
                : "skip";

            if (items.Count == 0)
            {
                return response;
            }

            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                await db.BeginTransaction();
                try
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        Enquiry item = items[i] ?? new Enquiry();
                        EnquiryBulkImportRowResult rowResult = new EnquiryBulkImportRowResult
                        {
                            row = i + 1,
                            name = string.IsNullOrWhiteSpace(item.name) ? "" : item.name.Trim()
                        };

                        try
                        {
                            if (string.IsNullOrWhiteSpace(item.name))
                            {
                                throw new Exception("Name is required");
                            }

                            item.organisation_id = request.organisation_id > 0
                                ? request.organisation_id
                                : item.organisation_id;
                            if (item.organisation_id <= 0)
                            {
                                throw new Exception("Organisation is required");
                            }

                            item.name = item.name.Trim();
                            item.email = string.IsNullOrWhiteSpace(item.email) ? "" : item.email.Trim();
                            item.mobile = WhatsAppInboundContactRules.NormalizePhoneDigits(item.mobile);
                            item.message = string.IsNullOrWhiteSpace(item.message) ? "" : item.message.Trim();
                            item.source = string.IsNullOrWhiteSpace(item.source) ? "Bulk Import" : item.source.Trim();
                            item.status = string.IsNullOrWhiteSpace(item.status) ? "new" : item.status.Trim().ToLowerInvariant();
                            item.notes = string.IsNullOrWhiteSpace(item.notes) ? "" : item.notes.Trim();
                            item.business_name = string.IsNullOrWhiteSpace(item.business_name) ? "" : item.business_name.Trim();
                            item.owner_name = string.IsNullOrWhiteSpace(item.owner_name) ? "" : item.owner_name.Trim();
                            item.category = string.IsNullOrWhiteSpace(item.category) ? "" : item.category.Trim();
                            item.website = string.IsNullOrWhiteSpace(item.website) ? "" : item.website.Trim();
                            item.google_maps_link = string.IsNullOrWhiteSpace(item.google_maps_link) ? "" : item.google_maps_link.Trim();
                            item.address = string.IsNullOrWhiteSpace(item.address) ? "" : item.address.Trim();
                            item.pin_code = string.IsNullOrWhiteSpace(item.pin_code) ? "" : item.pin_code.Trim();
                            item.area = string.IsNullOrWhiteSpace(item.area) ? "" : item.area.Trim();
                            item.city = string.IsNullOrWhiteSpace(item.city) ? "" : item.city.Trim();
                            item.state = string.IsNullOrWhiteSpace(item.state) ? "" : item.state.Trim();
                            item.lead_type = string.IsNullOrWhiteSpace(item.lead_type) ? "" : item.lead_type.Trim();
                            item.tags = string.IsNullOrWhiteSpace(item.tags) ? "" : item.tags.Trim();
                            item.is_active = true;

                            long existingId = 0;
                            if (!string.IsNullOrEmpty(item.mobile))
                            {
                                existingId = await FindActiveEnquiryIdByPhone(db, item.organisation_id, item.mobile);
                            }

                            if (existingId > 0)
                            {
                                if (duplicateMode == "skip")
                                {
                                    rowResult.success = true;
                                    rowResult.id = existingId;
                                    rowResult.action = "skipped";
                                    response.skipped++;
                                }
                                else
                                {
                                    item.id = existingId;
                                    await this.UpdateTransaction(db, item);
                                    rowResult.success = true;
                                    rowResult.id = existingId;
                                    rowResult.action = "updated";
                                    response.updated++;
                                }
                            }
                            else
                            {
                                await this.InsertTransaction(db, item);
                                rowResult.success = true;
                                rowResult.id = item.id;
                                rowResult.action = "imported";
                                response.imported++;
                            }
                        }
                        catch (Exception ex)
                        {
                            rowResult.success = false;
                            rowResult.action = "failed";
                            rowResult.error = string.IsNullOrWhiteSpace(ex.Message) ? "Failed to import row" : ex.Message;
                            response.failed++;
                        }

                        response.results.Add(rowResult);
                    }

                    await db.CommitTransaction();
                }
                catch
                {
                    await db.RollbackTransaction();
                    throw;
                }
            }

            return response;
        }

        private async Task<long> FindActiveEnquiryIdByPhone(IDb db, long organisationId, string phoneNormalized)
        {
            var variants = WhatsAppInboundContactRules.PhoneLookupVariants(phoneNormalized);
            if (variants.Count == 0) return 0;

            string p1 = variants[0];
            string p2 = variants.Count > 1 ? variants[1] : p1;
            string p3 = variants.Count > 2 ? variants[2] : p1;

            using var command = db.GetCommand(@"
                SELECT id
                FROM enquiries
                WHERE organisation_id = @organisation_id
                  AND is_active = TRUE
                  AND regexp_replace(COALESCE(mobile, ''), '[^0-9]', '', 'g') IN (@p1, @p2, @p3)
                ORDER BY updated_at DESC NULLS LAST, id DESC
                LIMIT 1;");
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(command, "p1", DbTypes.Types.String).Value = p1;
            db.AddParameter(command, "p2", DbTypes.Types.String).Value = p2;
            db.AddParameter(command, "p3", DbTypes.Types.String).Value = p3;
            using var reader = await db.Execute(command);
            if (await reader.ReadAsync())
            {
                return reader["id"] == DBNull.Value ? 0 : Convert.ToInt64(reader["id"]);
            }
            return 0;
        }
    }
}
