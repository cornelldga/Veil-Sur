using UnityEngine;

/// <summary>
/// Captured photo data, independent of its notebook preview.
/// </summary>
public class Photo : MonoBehaviour
{
    private Texture2D image;

    //subjectID is empty if there is no subject
    private string subjectId;

    public Texture ImageTexture => image;
    internal string SaveId { get; set; } = System.Guid.NewGuid().ToString("N");
    public const string DocumentScanSubjectId = "DocumentScan";
    public const string DocumentScanPrefix = "scan:";

    public string SubjectId()
    {
        return subjectId;
    }

    public bool HasSubject(string subjectId)
    {
        if (this.subjectId == subjectId) return true;
        if (this.subjectId == null || !this.subjectId.StartsWith(DocumentScanPrefix, System.StringComparison.Ordinal)) return false;

        // A scan also matches its original document, for the later document questions.
        return subjectId == DocumentScanSubjectId || this.subjectId.Substring(DocumentScanPrefix.Length) == subjectId;
    }

    public void SetImage(Texture2D image)
    {
        this.image = image;
    }

    public void SetSubject(string subjectId)
    {
        this.subjectId = subjectId;
    }
}
