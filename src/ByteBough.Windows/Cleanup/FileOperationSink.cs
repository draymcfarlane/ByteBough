using System.Runtime.InteropServices.Marshalling;
using ByteBough.Windows.Interop;

namespace ByteBough.Windows.Cleanup;

/// <summary>
/// Listens to one Recycle Bin operation. Its job is the guard (safety rule 2): just before deleting, Windows says
/// whether it will recycle the item. If it won't, the item would be gone for good, so the sink refuses it.
/// </summary>
/// <remarks>[GeneratedComClass] lets Windows call this C# object through COM.</remarks>
[GeneratedComClass]
internal sealed partial class FileOperationSink : IFileOperationProgressSink
{
    /// <summary>TSF_DELETE_RECYCLE_IF_POSSIBLE: Windows will put the item in the Recycle Bin.</summary>
    internal const uint TSF_DELETE_RECYCLE_IF_POSSIBLE = 0x80;

    /// <summary>COPYENGINE_E_USER_CANCELLED: the answer that stops this one delete.</summary>
    internal const int Refuse = unchecked((int)0x80270000);

    private const int S_OK = 0;

    /// <summary>True when Windows was about to delete permanently and the sink stopped it.</summary>
    public bool RefusedPermanentDelete { get; private set; }

    /// <summary>The HRESULT Windows reported after the delete, or null if it never got that far.</summary>
    public int? DeleteResult { get; private set; }

    public int PreDeleteItem(uint flags, IntPtr item)
    {
        if ((flags & TSF_DELETE_RECYCLE_IF_POSSIBLE) == 0)
        {
            RefusedPermanentDelete = true;
            return Refuse;
        }

        return S_OK;
    }

    public int PostDeleteItem(uint flags, IntPtr item, int result, IntPtr newlyCreated)
    {
        DeleteResult = result;
        return S_OK;
    }

    public int StartOperations() => S_OK;

    public int FinishOperations(int result) => S_OK;

    public int PreRenameItem(uint flags, IntPtr item, IntPtr newName) => S_OK;

    public int PostRenameItem(uint flags, IntPtr item, IntPtr newName, int result, IntPtr newlyCreated) => S_OK;

    public int PreMoveItem(uint flags, IntPtr item, IntPtr destinationFolder, IntPtr newName) => S_OK;

    public int PostMoveItem(uint flags, IntPtr item, IntPtr destinationFolder, IntPtr newName, int result, IntPtr newlyCreated) => S_OK;

    public int PreCopyItem(uint flags, IntPtr item, IntPtr destinationFolder, IntPtr newName) => S_OK;

    public int PostCopyItem(uint flags, IntPtr item, IntPtr destinationFolder, IntPtr newName, int result, IntPtr newlyCreated) => S_OK;

    public int PreNewItem(uint flags, IntPtr destinationFolder, IntPtr newName) => S_OK;

    public int PostNewItem(uint flags, IntPtr destinationFolder, IntPtr newName, IntPtr templateName, uint attributes, int result, IntPtr newItem) => S_OK;

    public int UpdateProgress(uint workTotal, uint workSoFar) => S_OK;

    public int ResetTimer() => S_OK;

    public int PauseTimer() => S_OK;

    public int ResumeTimer() => S_OK;
}
