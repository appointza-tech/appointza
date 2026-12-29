using Amazon.Util.Internal.PlatformServices;
using appointza.AwsS3;
using appointza.Models;
using appointza.Utils;
using Microsoft.Extensions.Options;
using System.Data.Common;
using System.Net.Mime;

namespace appointza.Services
{
    public class FilesService
    {
        IDbProvider dbprovider;
        IQueryBuilderProvider querybuilderprovider;
        RequestState requeststate;
        ApplicationEnvironment applicationenvironment;
        AwsS3Service awss3service;
        TenantAccessService tenantAccess;
        public FilesService(IDbProvider dbprovider, IQueryBuilderProvider querybuilderprovider, RequestState requeststate, IOptions<ApplicationEnvironment> applicationenvironment, AwsS3Service awss3service, TenantAccessService tenantAccess)
        {
            this.dbprovider = dbprovider;
            this.querybuilderprovider = querybuilderprovider;
            this.requeststate = requeststate;
            this.applicationenvironment = applicationenvironment.Value;
            this.awss3service = awss3service;
            this.tenantAccess = tenantAccess;
        }
        public async Task<List<Files>> Select(FilesSelectReq req)
        {
            var scope = await tenantAccess.GetAsync();
            scope.RequireUser();
            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                var rows = await this.SelectTransaction(db, req ?? new FilesSelectReq());
                var visible = new List<Files>();
                foreach (var file in rows)
                {
                    if (file.createdby == scope.UserId)
                    {
                        visible.Add(file);
                    }
                    else if (scope.IsOrgOperator && await IsReferencedAsync(db, file.id, scope.OrganisationId))
                    {
                        visible.Add(file);
                    }
                }
                foreach (var file in visible)
                {
                    // Listing returns metadata only. Bytes stay on Files/Get.
                    file.content = Array.Empty<byte>();
                }
                return visible;
            }
        }
        public async Task<List<Files>> SelectTransaction(IDb db, FilesSelectReq req)
        {
            List<Files> result = new List<Files>();
            string query = @"
                SELECT Files.id,Files.type,Files.version,Files.createdby,Files.createdon,Files.modifiedby,Files.modifiedon,Files.attributes,Files.isactive,Files.issuspended,Files.parentid,Files.isfactory,Files.notes
                FROM Files
                ";
            var queryBuilder = querybuilderprovider.GetQueryBuilder(query);
            if (req.id > 0)
            {
                queryBuilder.AddParameter("Files.id", "=", "id", req.id, DbTypes.Types.Long);
            }
            queryBuilder.AddParameter("Files.isactive", "=", "isactive", true, DbTypes.Types.Boolean);

            queryBuilder.AddOrderBy(QueryBuilder.Order.ASC, "Files.id");
            var paging = ListPaging.Normalize(req.page, req.pageSize, ListPaging.FilesDefaultPageSize, ListPaging.FilesMaxPageSize);
            queryBuilder.AddLimitOffset(paging.pageSize, paging.offset);
            var command = queryBuilder.GetCommand(db);
            using (DbDataReader reader = await db.Execute(command))
            {
                while (await reader.ReadAsync())
                {
                    Files temp = new Files();
                    temp.id = reader["id"] == DBNull.Value ? 0 : Convert.ToInt64(reader["id"]);
                    temp.type = reader["type"] == DBNull.Value ? "" : reader["type"].ToString();
                    temp.content = Array.Empty<byte>();
                    temp.version = reader["version"] == DBNull.Value ? 0 : Convert.ToInt32(reader["version"]);
                    temp.createdby = reader["createdby"] == DBNull.Value ? 0 : Convert.ToInt64(reader["createdby"]);
                    temp.createdon = reader["createdon"] == DBNull.Value ? Base.GetMinimumDate() : Convert.ToDateTime(reader["createdon"]);
                    temp.modifiedby = reader["modifiedby"] == DBNull.Value ? 0 : Convert.ToInt64(reader["modifiedby"]);
                    temp.modifiedon = reader["modifiedon"] == DBNull.Value ? Base.GetMinimumDate() : Convert.ToDateTime(reader["modifiedon"]);
                    temp.attributes_json = reader["attributes"] == DBNull.Value ? "null" : reader["attributes"].ToString();
                    temp.isactive = reader["isactive"] == DBNull.Value ? false : Convert.ToBoolean(reader["isactive"]);
                    temp.issuspended = reader["issuspended"] == DBNull.Value ? false : Convert.ToBoolean(reader["issuspended"]);
                    temp.parentid = reader["parentid"] == DBNull.Value ? 0 : Convert.ToInt64(reader["parentid"]);
                    temp.isfactory = reader["isfactory"] == DBNull.Value ? false : Convert.ToBoolean(reader["isfactory"]);
                    temp.notes = reader["notes"] == DBNull.Value ? "" : reader["notes"].ToString();
                    result.Add(temp);
                }
            }
            return result;
        }
        public async Task<Files> Insert(Files files)
        {
            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                await this.InsertTransaction(db, files);
            }
            return files;
        }
        public async Task InsertTransaction(IDb db, Files files)
        {
            String query = @"
                INSERT INTO Files (
                    type,content,version,createdby,createdon,modifiedby,modifiedon,attributes,isactive,issuspended,parentid,isfactory,notes
                )
                VALUES (
                   @type,@content,@version,@createdby,@createdon,@modifiedby,@modifiedon,@attributes,@isactive,@issuspended,@parentid,@isfactory,@notes
                )
                RETURNING id;
                ";
            files.isactive = true;
            files.version = 1;
            files.createdon = DateTime.UtcNow;
            var actorId = CallerScope.ActorId(requeststate.usercontext);
            files.createdby = actorId;
            files.modifiedon = DateTime.UtcNow;
            files.modifiedby = actorId;

            DbCommand command = db.GetCommand(query);

            db.AddParameter(command, "type", DbTypes.Types.String).Value = files.type ?? "";
            db.AddParameter(command, "content", DbTypes.Types.ByteArray).Value = files.content ?? Array.Empty<byte>();
            db.AddParameter(command, "version", DbTypes.Types.Integer).Value = files.version;
            db.AddParameter(command, "createdby", DbTypes.Types.Long).Value = files.createdby;
            db.AddParameter(command, "createdon", DbTypes.Types.DateTime).Value = files.createdon;
            db.AddParameter(command, "modifiedby", DbTypes.Types.Long).Value = files.modifiedby;
            db.AddParameter(command, "modifiedon", DbTypes.Types.DateTime).Value = files.modifiedon;
            db.AddParameter(command, "attributes", DbTypes.Types.Json).Value = files.attributes_json;
            db.AddParameter(command, "isactive", DbTypes.Types.Boolean).Value = files.isactive;
            db.AddParameter(command, "issuspended", DbTypes.Types.Boolean).Value = files.issuspended;
            db.AddParameter(command, "parentid", DbTypes.Types.Long).Value = files.parentid;
            db.AddParameter(command, "isfactory", DbTypes.Types.Boolean).Value = files.isfactory;
            db.AddParameter(command, "notes", DbTypes.Types.String).Value = String.IsNullOrEmpty(files.notes) ? "" : files.notes;

            using (DbDataReader reader = await db.Execute(command))
            {
                if (await reader.ReadAsync())
                {
                    files.id = reader["id"] == DBNull.Value ? 0 : Convert.ToInt64(reader["id"]);
                }
            }
        }
        public async Task<Files> Update(Files files)
        {
            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                await this.UpdateTransaction(db, files);
            }
            return files;
        }
        public async Task<bool> UpdateTransaction(IDb db, Files files)
        {
            bool result = false;
            String query = @"
                UPDATE Files
                    SET 
                        type = @type,content = @content,modifiedby = @modifiedby,modifiedon = @modifiedon,attributes = @attributes,issuspended = @issuspended,parentid = @parentid,isfactory = @isfactory,notes = @notes,
                        version = version + 1
                ";

            var queryBuilder = querybuilderprovider.GetQueryBuilder(query);

            queryBuilder.AddParameter("id", "=", "id", files.id, DbTypes.Types.Long);

            if (files.version > 0)
            {
                queryBuilder.AddParameter("version", "=", "version", files.version, DbTypes.Types.Integer);
            }

            var command = queryBuilder.GetCommand(db);

            files.modifiedon = DateTime.UtcNow;
            files.modifiedby = requeststate.usercontext.userid;

            db.AddParameter(command, "id", DbTypes.Types.Long).Value = files.id;
            db.AddParameter(command, "type", DbTypes.Types.String).Value = files.type;
            db.AddParameter(command, "content", DbTypes.Types.ByteArray).Value = files.content;
            db.AddParameter(command, "version", DbTypes.Types.Integer).Value = files.version;
            db.AddParameter(command, "modifiedby", DbTypes.Types.Long).Value = files.modifiedby;
            db.AddParameter(command, "modifiedon", DbTypes.Types.DateTime).Value = files.modifiedon;
            db.AddParameter(command, "attributes", DbTypes.Types.Json).Value = files.attributes_json;
            db.AddParameter(command, "issuspended", DbTypes.Types.Boolean).Value = files.issuspended;
            db.AddParameter(command, "parentid", DbTypes.Types.Long).Value = files.parentid;
            db.AddParameter(command, "isfactory", DbTypes.Types.Boolean).Value = files.isfactory;
            db.AddParameter(command, "notes", DbTypes.Types.String).Value = String.IsNullOrEmpty(files.notes) ? "" : files.notes;

            if (await db.ExecuteNonQuery(command) > 0)
            {
                files.version = files.version + 1;
                result = true;
            }
            return result;
        }
        public async Task<bool> Delete(FilesDeleteReq files)
        {
            bool result = false;
            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                result = await this.DeleteTransaction(db, files);

            }
            return result;
        }
        public async Task<bool> DeleteTransaction(IDb db, FilesDeleteReq files)
        {
            bool result = false;
            String query = @"
                UPDATE Files
                SET isactive = '0',
                    version = version + 1,
                    modifiedon = @modifiedon,
                    modifiedby = @modifiedby 
                ";
            var queryBuilder = querybuilderprovider.GetQueryBuilder(query);
            queryBuilder.AddParameter("id", "=", "id", files.id, DbTypes.Types.Long);
            if (files.version > 0)
            {
                queryBuilder.AddParameter("version", "=", "version", files.version, DbTypes.Types.Integer);
            }
            DbCommand command = queryBuilder.GetCommand(db);
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = files.id;
            db.AddParameter(command, "version", DbTypes.Types.Integer).Value = files.version;
            db.AddParameter(command, "modifiedby", DbTypes.Types.Long).Value = requeststate.usercontext.userid;
            db.AddParameter(command, "modifiedon", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            if (await db.ExecuteNonQuery(command) > 0)
            {
                result = true;
            }
            return result;
        }
        public async Task<List<long>> Upload(List<IFormFile> files)
        {
            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                return await UploadTransaction(db, files);
            }
        }
        public async Task<List<long>> UploadTransaction(IDb db, List<IFormFile> files)
        {
            List<long> result = new List<long>();

            foreach (var item in files)
            {
                if (item.Length == 0)
                {
                    continue;
                }

                await using Stream fileStream = item.OpenReadStream();
                using var buffer = new MemoryStream();
                await fileStream.CopyToAsync(buffer);
                var content = buffer.ToArray();

                Files file = new Files();
                file.type = item.FileName.Split('.').Last();
                if (!applicationenvironment.awss3config.iss3enabled)
                {
                    file.content = content;
                }
                else
                {
                    file.content = new byte[] { };
                }
                await InsertTransaction(db, file);

                if (applicationenvironment.awss3config.iss3enabled)
                {
                    await awss3service.WriteObj(file.id.ToString(), content);
                }

                result.Add(file.id);
            }

            return result;
        }
        public async Task<Files> Get(long id)
        {
            using var db = await dbprovider.GetDb();
            await db.Connect();
            var fileList = await this.SelectTransaction(db, new FilesSelectReq() { id = id });
            if (fileList.Count == 0)
            {
                throw new AppException(AppException.ErrorCodes.FileNotFound);
            }

            var file = fileList[0];
            var scope = await tenantAccess.GetAsync();
            var allowed = (scope.IsAuthenticated && file.createdby == scope.UserId)
                || await IsReferencedAsync(db, file.id, 0)
                || (scope.IsOrgOperator && await IsReferencedAsync(db, file.id, scope.OrganisationId));
            if (!allowed)
            {
                // Same response as a missing id so anonymous callers cannot probe private files.
                throw new AppException(AppException.ErrorCodes.FileNotFound);
            }

            if (file.content.Length == 0)
            {
                if (applicationenvironment.awss3config.iss3enabled)
                {
                    file.content = await awss3service.GetObj(file.id.ToString());
                }

                // SelectTransaction intentionally omits Files.content for list calls; load bytes here.
                if (file.content.Length == 0)
                {
                    file.content = await SelectContentByIdTransaction(db, file.id);
                }
            }

            return file;
        }

        async Task<byte[]> SelectContentByIdTransaction(IDb db, long id)
        {
            const string sql = @"
                SELECT content
                FROM Files
                WHERE id = @id
                  AND isactive = TRUE
                LIMIT 1";
            var command = db.GetCommand(sql);
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = id;
            using var reader = await db.Execute(command);
            if (await reader.ReadAsync() && reader["content"] != DBNull.Value)
            {
                return (byte[])reader["content"];
            }

            return Array.Empty<byte>();
        }

        async Task<bool> IsReferencedAsync(IDb db, long id, long organisationId)
        {
            const string sql = @"
                SELECT 1
                WHERE EXISTS (
                    SELECT 1 FROM organisation o
                    WHERE (o.imageid = @id OR o.organisationlogo = @id)
                      AND (@org = 0 OR o.id = @org)
                )
                OR EXISTS (
                    SELECT 1 FROM organisationlocation ol
                    WHERE COALESCE(ol.images::text, '') ~ @pattern
                      AND (@org = 0 OR ol.organisationid = @org)
                )
                OR EXISTS (
                    SELECT 1 FROM organisationservices s
                    WHERE COALESCE(s.attributes::text, '') ~ @pattern
                      AND (@org = 0 OR s.organisationid = @org)
                )
                OR EXISTS (
                    SELECT 1 FROM events e
                    WHERE COALESCE(e.images::text, '') ~ @pattern
                      AND (@org = 0 OR e.organisation_id = @org)
                )
                OR EXISTS (
                    SELECT 1 FROM referencevalue rv
                    WHERE rv.referencetypeid = 5
                      AND rv.isactive = TRUE
                      AND (
                          COALESCE(rv.notes, '') ~ @pattern
                          OR COALESCE(rv.description, '') ~* @file_url_pattern
                      )
                      AND (@org = 0 OR rv.organizationid = @org)
                )
                OR EXISTS (
                    SELECT 1 FROM organisation_rooms r
                    WHERE r.isactive = TRUE
                      AND (
                          COALESCE(r.main_photo, '') ~ @pattern
                          OR COALESCE(r.gallery_photos::text, '') ~ @pattern
                      )
                      AND (@org = 0 OR r.organisation_id = @org)
                )
                OR EXISTS (
                    SELECT 1 FROM organisation_hospitality_profile hp
                    WHERE (
                          COALESCE(hp.packages::text, '') ~ @pattern
                          OR COALESCE(hp.nearby_places::text, '') ~ @pattern
                      )
                      AND (@org = 0 OR hp.organisation_id = @org)
                )
                OR (
                    @org > 0 AND EXISTS (
                        SELECT 1 FROM appoinment a
                        WHERE a.organisationid = @org
                          AND (
                            COALESCE(a.fileid::text, '') ~ @pattern
                            OR COALESCE(a.attributes::text, '') ~ @pattern
                          )
                    )
                )
                LIMIT 1";
            var command = db.GetCommand(sql);
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = id;
            db.AddParameter(command, "org", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(command, "pattern", DbTypes.Types.String).Value = "(^|[^0-9])" + id + "([^0-9]|$)";
            db.AddParameter(command, "file_url_pattern", DbTypes.Types.String).Value = @"api/files/get\?id=" + id + @"([^0-9]|$)";
            using var reader = await db.Execute(command);
            return await reader.ReadAsync();
        }
    }
}
