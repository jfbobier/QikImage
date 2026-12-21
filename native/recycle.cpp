#include "core.h"
#include <shlobj.h>
#include <shobjidl.h>
#include <wrl/client.h>
using Microsoft::WRL::ComPtr;

// Called on the UI STA. Decline network paths and volumes without a bin.
// Retain the shell's warning if a file cannot be recycled.
API int Recycle(HWND owner, const wchar_t* path) noexcept {
    wchar_t root[MAX_PATH]{};
    SHQUERYRBINFO info{sizeof(SHQUERYRBINFO),0,0};
    auto attrs = GetFileAttributesW(path);
    if (attrs == INVALID_FILE_ATTRIBUTES || (attrs & FILE_ATTRIBUTE_DIRECTORY) ||
        !GetVolumePathNameW(path,root,MAX_PATH) || GetDriveTypeW(root)!=DRIVE_FIXED ||
        FAILED(SHQueryRecycleBinW(root,&info))) return 0;
    ComPtr<IFileOperation> shell;
    ComPtr<IShellItem> item;
    BOOL aborted = TRUE;
    if (FAILED(CoCreateInstance(CLSID_FileOperation,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&shell))) ||
        FAILED(shell->SetOwnerWindow(owner)) ||
        FAILED(shell->SetOperationFlags(FOFX_RECYCLEONDELETE | FOFX_ADDUNDORECORD |
                                       FOF_ALLOWUNDO | FOF_WANTNUKEWARNING | FOF_SILENT | FOF_NOCONFIRMATION)) ||
        FAILED(SHCreateItemFromParsingName(path,nullptr,IID_PPV_ARGS(&item))) ||
        FAILED(shell->DeleteItem(item.Get(),nullptr)) || FAILED(shell->PerformOperations()) ||
        FAILED(shell->GetAnyOperationsAborted(&aborted))) return 0;
    return !aborted;
}
