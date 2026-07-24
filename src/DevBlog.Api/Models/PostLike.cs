namespace DevBlog.Api.Models;

public class PostLike
{
    public int Id { get; set; }
    public int PostId { get; set; }
    public Post Post { get; set; } = null!;
    public string IpHash { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}
