using PhotoStudio.Domain.Common;

namespace PhotoStudio.Domain.Entities;

/// <summary>Private photo gallery, opened with a secret link and a PIN.</summary>
public class ClientGallery : BaseEntity
{
    public string Title { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;

    /// <summary>Full access: see all photos, choose favourites.</summary>
    public string Pin { get; set; } = string.Empty;

    /// <summary>Guests only see the photos found with their selfie.</summary>
    public string GuestPin { get; set; } = string.Empty;

    public int? ShootId { get; set; }
    public Shoot? Shoot { get; set; }
    public DateOnly? ExpiresOn { get; set; }
    public bool AllowDownload { get; set; } = true;
    public bool FaceSearch { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<GalleryPhoto> Photos { get; set; } = new List<GalleryPhoto>();
}

public class GalleryPhoto : BaseEntity
{
    public int ClientGalleryId { get; set; }
    public ClientGallery ClientGallery { get; set; } = null!;

    /// <summary>Unguessable id used in image URLs.</summary>
    public Guid PublicId { get; set; } = Guid.NewGuid();
    public string FileName { get; set; } = string.Empty;
    public string FileKey { get; set; } = string.Empty;
    public string PreviewKey { get; set; } = string.Empty;
    public bool IsLiked { get; set; }
    public bool FacesIndexed { get; set; }

    public ICollection<GalleryFace> Faces { get; set; } = new List<GalleryFace>();
}

/// <summary>Numeric description (128 floats) of one face in a photo, used to find a guest's photos.</summary>
public class GalleryFace : BaseEntity
{
    public int GalleryPhotoId { get; set; }
    public GalleryPhoto GalleryPhoto { get; set; } = null!;
    public byte[] Descriptor { get; set; } = [];
}