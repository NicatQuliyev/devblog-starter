#!/usr/bin/env node
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { z } from "zod";
import { DatabaseSync } from "node:sqlite";
import path from "node:path";
import { fileURLToPath } from "node:url";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const DB_PATH = path.resolve(__dirname, "..", "src", "DevBlog.Api", "devblog.db");

function formatPostAsMarkdown(post) {
  const publishedAt = post.PublishedAt ? post.PublishedAt.split(".")[0].replace("T", " ") : "";
  const tags = post.Tags
    ? post.Tags.split(",").map((t) => t.trim()).filter(Boolean).map((t) => `\`${t}\``).join(" ")
    : "_(yok)_";

  return [
    `# ${post.Title}`,
    "",
    `**Yazar:** ${post.AuthorUsername}`,
    `**Yayın Tarihi:** ${publishedAt}`,
    `**Okuma Süresi:** ${post.ReadingTimeMinutes} dk`,
    `**Etiketler:** ${tags}`,
    `**Slug:** \`${post.Slug}\``,
    "",
    "---",
    "",
    post.Content,
  ].join("\n");
}

function slugify(text) {
  return text
    .toString()
    .trim()
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "");
}

function estimateReadingTimeMinutes(content) {
  const wordCount = content.trim().split(/\s+/).filter(Boolean).length;
  return Math.max(1, Math.ceil(wordCount / 200));
}

function formatSqliteDateTime(date) {
  const pad = (n, len = 2) => String(n).padStart(len, "0");
  return (
    `${date.getUTCFullYear()}-${pad(date.getUTCMonth() + 1)}-${pad(date.getUTCDate())} ` +
    `${pad(date.getUTCHours())}:${pad(date.getUTCMinutes())}:${pad(date.getUTCSeconds())}`
  );
}

function searchPosts(db, title) {
  const stmt = db.prepare(`
    SELECT p.Title, p.Content, p.Slug, p.Tags, p.PublishedAt, p.ReadingTimeMinutes, u.Username as AuthorUsername
    FROM Posts p
    JOIN Users u ON u.Id = p.AuthorId
    WHERE p.Title LIKE ? COLLATE NOCASE
    ORDER BY
      CASE
        WHEN p.Title = ? COLLATE NOCASE THEN 0
        WHEN p.Title LIKE ? COLLATE NOCASE THEN 1
        ELSE 2
      END,
      p.PublishedAt DESC
  `);

  return stmt.all(`%${title}%`, title, `${title}%`);
}

const server = new McpServer({
  name: "devblog-post-search",
  version: "1.0.0",
});

server.registerTool(
  "search_post",
  {
    title: "Post Ara",
    description:
      "DevBlog Starter SQLite veritabanında (devblog.db) başlığa göre post arar ve en uygun eşleşmeyi markdown formatında döner. Diğer eşleşen postların başlıkları da ayrıca listelenir.",
    inputSchema: {
      title: z.string().min(1).describe("Aranacak post başlığı veya başlığın bir kısmı"),
    },
  },
  async ({ title }) => {
    const db = new DatabaseSync(DB_PATH, { readOnly: true });
    try {
      const matches = searchPosts(db, title);

      if (matches.length === 0) {
        return {
          content: [
            {
              type: "text",
              text: `"${title}" ile eşleşen bir post bulunamadı.`,
            },
          ],
        };
      }

      const [best, ...rest] = matches;
      let text = formatPostAsMarkdown(best);

      if (rest.length > 0) {
        text += `\n\n---\n\n_Diğer eşleşen postlar (${rest.length}):_\n`;
        text += rest.map((p) => `- ${p.Title}`).join("\n");
      }

      return {
        content: [{ type: "text", text }],
      };
    } finally {
      db.close();
    }
  }
);

server.registerTool(
  "create_post",
  {
    title: "Post Oluştur",
    description:
      "DevBlog Starter SQLite veritabanında (devblog.db) yeni bir post oluşturur. Slug belirtilmezse başlıktan otomatik üretilir; slug zaten kullanılıyorsa hata döner. Yazar kullanıcı adı belirtilmezse 'admin' kullanılır.",
    inputSchema: {
      title: z.string().min(1).describe("Post başlığı"),
      content: z.string().min(1).describe("Post içeriği (markdown)"),
      tags: z
        .string()
        .optional()
        .describe("Virgülle ayrılmış etiketler (örn. 'angular,typescript'). Belirtilmezse boş bırakılır."),
      slug: z
        .string()
        .optional()
        .describe("URL slug'ı. Belirtilmezse başlıktan otomatik üretilir."),
      authorUsername: z
        .string()
        .optional()
        .describe("Yazarın kullanıcı adı. Belirtilmezse 'admin' kullanılır."),
    },
  },
  async ({ title, content, tags, slug, authorUsername }) => {
    const db = new DatabaseSync(DB_PATH);
    try {
      const username = authorUsername?.trim() || "admin";
      const author = db
        .prepare("SELECT Id FROM Users WHERE Username = ? COLLATE NOCASE")
        .get(username);

      if (!author) {
        return {
          content: [
            {
              type: "text",
              text: `"${username}" adında bir kullanıcı bulunamadı.`,
            },
          ],
          isError: true,
        };
      }

      const finalSlug = slug?.trim() ? slugify(slug) : slugify(title);
      if (!finalSlug) {
        return {
          content: [
            {
              type: "text",
              text: "Geçerli bir slug üretilemedi; lütfen farklı bir başlık veya slug belirtin.",
            },
          ],
          isError: true,
        };
      }

      const existing = db
        .prepare("SELECT Id FROM Posts WHERE Slug = ? COLLATE NOCASE")
        .get(finalSlug);

      if (existing) {
        return {
          content: [
            {
              type: "text",
              text: `"${finalSlug}" slug'ı zaten kullanılıyor. Farklı bir başlık veya slug belirtin.`,
            },
          ],
          isError: true,
        };
      }

      const publishedAt = formatSqliteDateTime(new Date());
      const readingTimeMinutes = estimateReadingTimeMinutes(content);
      const normalizedTags = tags?.trim() ?? "";

      const result = db
        .prepare(
          `INSERT INTO Posts (Title, Content, Slug, Tags, PublishedAt, ReadingTimeMinutes, AuthorId)
           VALUES (?, ?, ?, ?, ?, ?, ?)`
        )
        .run(title, content, finalSlug, normalizedTags, publishedAt, readingTimeMinutes, author.Id);

      return {
        content: [
          {
            type: "text",
            text: `Post oluşturuldu.\n\n**Id:** ${result.lastInsertRowid}\n**Slug:** \`${finalSlug}\`\n**Yayın Tarihi:** ${publishedAt}\n**Okuma Süresi:** ${readingTimeMinutes} dk`,
          },
        ],
      };
    } finally {
      db.close();
    }
  }
);

const transport = new StdioServerTransport();
await server.connect(transport);
