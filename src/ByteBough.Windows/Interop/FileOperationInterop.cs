using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace ByteBough.Windows.Interop;

// The Windows shell's file-operation COM interfaces (shobjidl_core.h). [GeneratedComInterface] makes the
// COM plumbing at build time, like [LibraryImport] does for plain functions. A COM interface is a table of
// function pointers, so every method must be listed in the header's order, even the ones ByteBough never calls.

internal static class FileOperationIds
{
    public static readonly Guid FileOperationClass = new("3ad05575-8857-4850-9277-11b85bdb8e09");
    public static readonly Guid FileOperation = new("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8");
    public static readonly Guid ShellItem = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");
}

/// <summary>A file or folder as the shell sees it. ByteBough only hands these to IFileOperation.</summary>
[GeneratedComInterface]
[Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
internal partial interface IShellItem
{
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8")]
internal partial interface IFileOperation
{
    void Advise(IFileOperationProgressSink sink, out uint cookie);

    void Unadvise(uint cookie);

    void SetOperationFlags(uint flags);

    void SetProgressMessage(string message);

    void SetProgressDialog(IntPtr dialog);

    void SetProperties(IntPtr properties);

    void SetOwnerWindow(IntPtr owner);

    void ApplyPropertiesToItem(IntPtr item);

    void ApplyPropertiesToItems(IntPtr items);

    void RenameItem(IntPtr item, string newName, IntPtr sink);

    void RenameItems(IntPtr items, string newName);

    void MoveItem(IntPtr item, IntPtr destinationFolder, IntPtr newName, IntPtr sink);

    void MoveItems(IntPtr items, IntPtr destinationFolder);

    void CopyItem(IntPtr item, IntPtr destinationFolder, IntPtr copyName, IntPtr sink);

    void CopyItems(IntPtr items, IntPtr destinationFolder);

    void DeleteItem(IShellItem item, IFileOperationProgressSink? sink);

    void DeleteItems(IntPtr items);

    void NewItem(IntPtr destinationFolder, uint attributes, IntPtr name, IntPtr templateName, IntPtr sink);

    /// <summary>Runs what was queued. Returns the HRESULT rather than throwing, so a refused item isn't an exception.</summary>
    [PreserveSig]
    int PerformOperations();

    [PreserveSig]
    int GetAnyOperationsAborted(out int aborted);
}

/// <summary>Windows calls this before and after each step of a file operation. Every method returns an HRESULT.</summary>
[GeneratedComInterface]
[Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2")]
internal partial interface IFileOperationProgressSink
{
    [PreserveSig]
    int StartOperations();

    [PreserveSig]
    int FinishOperations(int result);

    [PreserveSig]
    int PreRenameItem(uint flags, IntPtr item, IntPtr newName);

    [PreserveSig]
    int PostRenameItem(uint flags, IntPtr item, IntPtr newName, int result, IntPtr newlyCreated);

    [PreserveSig]
    int PreMoveItem(uint flags, IntPtr item, IntPtr destinationFolder, IntPtr newName);

    [PreserveSig]
    int PostMoveItem(uint flags, IntPtr item, IntPtr destinationFolder, IntPtr newName, int result, IntPtr newlyCreated);

    [PreserveSig]
    int PreCopyItem(uint flags, IntPtr item, IntPtr destinationFolder, IntPtr newName);

    [PreserveSig]
    int PostCopyItem(uint flags, IntPtr item, IntPtr destinationFolder, IntPtr newName, int result, IntPtr newlyCreated);

    [PreserveSig]
    int PreDeleteItem(uint flags, IntPtr item);

    [PreserveSig]
    int PostDeleteItem(uint flags, IntPtr item, int result, IntPtr newlyCreated);

    [PreserveSig]
    int PreNewItem(uint flags, IntPtr destinationFolder, IntPtr newName);

    [PreserveSig]
    int PostNewItem(uint flags, IntPtr destinationFolder, IntPtr newName, IntPtr templateName, uint attributes, int result, IntPtr newItem);

    [PreserveSig]
    int UpdateProgress(uint workTotal, uint workSoFar);

    [PreserveSig]
    int ResetTimer();

    [PreserveSig]
    int PauseTimer();

    [PreserveSig]
    int ResumeTimer();
}
