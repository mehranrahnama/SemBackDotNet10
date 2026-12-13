using Common.controller.dto.request;
using Common.controller.dto.response;
using Common.enums;
namespace Common.service.interf;
// Legacy synchronous domain contract. The HTTP adapter uses its own async contract.
public interface StoredAttachmentService
{
    StoredAttachmentResDto CreateAttachment(CreateAttachmentDto dto, IFormFile? file);
    DownloadFileResDto GetFiles(long entityId, EntityNames entityName);
    List<StoredAttachmentResDto> GetFilesDetail(string entityId, EntityNames entityName);
    DownloadFileResDto GetFile(long attachmentId);
    void DeleteById(long attachmentId);
    void Edit(EditAttachmentDto dto, IFormFile? file);
    bool HasUploadedFile(EntityNames entityName,string entityId);
    void DeleteByResourceAndEntityIds(EntityNames resource,List<long> entityIds);
    HashSet<long> FindEntityIdsWithUploadedFile(EntityNames resource,List<long> entityIds);
}
