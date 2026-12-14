export interface Env {
    GITHUB_OWNER: string;
    GITHUB_REPO: string;
    BASE_BRANCH: string;
    GITHUB_TOKEN: string;
    // JSON string: { "<kişiye özel anahtar>": "Görünen ad", ... } — TEK paylaşılan
    // anahtar değil, kişi başına ayrı anahtar. Böylece bir anahtar sızarsa yalnız
    // o kişininki iptal edilir (APP_KEYS'ten çıkarılıp yeniden deploy edilir),
    // ve PR'daki "Gönderen" bilgisi istemcinin iddiasına değil, hangi anahtarın
    // kullanıldığına dayanır — biri başka birinin adını kullanamaz.
    APP_KEYS: string;
}

const ALLOWED_PROJECTS = new Set(["app", "admin"]);
const LANGUAGE_PATTERN = /^[a-z]{2,8}$/;
const GITHUB_API = "https://api.github.com";

interface SubmitRequest {
    project: string;
    language: string;
    content: string;
}

export default {
    async fetch(request: Request, env: Env): Promise<Response> {
        const url = new URL(request.url);

        if (request.method === "GET" && url.pathname === "/health") {
            return json({ ok: true, service: "i18n-translator-relay" });
        }

        if (request.method !== "POST" || url.pathname !== "/submit") {
            return json({ ok: false, error: "Bilinmeyen uç nokta." }, 404);
        }

        // Kişiye özel anahtar doğrulaması. Bu, uygulamanın kendisi kadar güvenli
        // olabilir (dağıtılan .exe'den çıkarılabilir) — asıl güvenlik public
        // repodaki branch koruması + senin PR review'un. Buradaki fayda: anahtar
        // sızarsa yalnız O KİŞİNİN girişi iptal edilir, herkesinki değil; ve PR'da
        // "kim gönderdi" bilgisi sahte olamaz çünkü istemcinin beyanına değil,
        // kullanılan anahtara dayanır.
        const providedKey = request.headers.get("X-App-Key") ?? "";
        const submittedBy = lookupKeyOwner(env, providedKey);
        if (!submittedBy) {
            return json({ ok: false, error: "Yetkisiz." }, 401);
        }

        let body: SubmitRequest;
        try {
            body = await request.json();
        } catch {
            return json({ ok: false, error: "Geçersiz istek gövdesi (JSON bekleniyor)." }, 400);
        }

        const validationError = validate(body);
        if (validationError) {
            return json({ ok: false, error: validationError }, 400);
        }

        try {
            const result = await openTranslationPullRequest(env, body, submittedBy);
            return json({ ok: true, ...result });
        } catch (err) {
            const message = err instanceof Error ? err.message : String(err);
            return json({ ok: false, error: `GitHub işlemi başarısız: ${message}` }, 502);
        }
    },
};

function lookupKeyOwner(env: Env, providedKey: string): string | null {
    if (!providedKey || !env.APP_KEYS) return null;
    try {
        const keys = JSON.parse(env.APP_KEYS) as Record<string, string>;
        const name = keys[providedKey];
        return name ? sanitizeNote(name) : null;
    } catch {
        return null; // APP_KEYS bozuksa güvenli taraf: kimseyi doğrulama
    }
}

function validate(body: SubmitRequest): string | null {
    if (!body || typeof body !== "object") return "İstek gövdesi eksik.";
    if (!ALLOWED_PROJECTS.has(body.project)) return `Geçersiz proje: '${body.project}'.`;
    if (typeof body.language !== "string" || !LANGUAGE_PATTERN.test(body.language)) {
        return `Geçersiz dil kodu: '${body.language}'.`;
    }
    if (typeof body.content !== "string" || body.content.trim().length === 0) {
        return "Dosya içeriği boş.";
    }
    try {
        JSON.parse(body.content);
    } catch {
        return "Dosya içeriği geçerli bir JSON değil.";
    }
    return null;
}

async function openTranslationPullRequest(env: Env, body: SubmitRequest, submittedBy: string) {
    const { GITHUB_OWNER: owner, GITHUB_REPO: repo, BASE_BRANCH: base, GITHUB_TOKEN: token } = env;
    const path = `${body.project}/locales/${body.language}.json`;

    const baseSha = await githubRequest<{ object: { sha: string } }>(
        token,
        `/repos/${owner}/${repo}/git/ref/heads/${base}`,
    ).then((r) => r.object.sha);

    const branchName = `translate/${body.project}-${body.language}-${Date.now()}`;
    await githubRequest(token, `/repos/${owner}/${repo}/git/refs`, {
        method: "POST",
        body: { ref: `refs/heads/${branchName}`, sha: baseSha },
    });

    const existingSha = await githubRequest<{ sha: string }>(
        token,
        `/repos/${owner}/${repo}/contents/${path}?ref=${encodeURIComponent(base)}`,
    )
        .then((r) => r.sha)
        .catch(() => undefined); // dosya henüz yoksa (yeni dil) 404 normaldir

    await githubRequest(token, `/repos/${owner}/${repo}/contents/${path}`, {
        method: "PUT",
        body: {
            message: `Çeviri güncellemesi: ${body.project}/${body.language}.json (${submittedBy})`,
            content: toBase64Utf8(body.content),
            branch: branchName,
            sha: existingSha,
        },
    });

    const pr = await githubRequest<{ html_url: string; number: number }>(
        token,
        `/repos/${owner}/${repo}/pulls`,
        {
            method: "POST",
            body: {
                title: `Çeviri: ${body.project}/${body.language}.json — ${submittedBy}`,
                head: branchName,
                base,
                body: `Çeviri Aracı üzerinden gönderildi.\n\nGönderen: ${submittedBy}`,
            },
        },
    );

    return { pullRequestUrl: pr.html_url, pullRequestNumber: pr.number, branch: branchName };
}

async function githubRequest<T>(
    token: string,
    path: string,
    init?: { method: string; body: unknown },
): Promise<T> {
    const response = await fetch(`${GITHUB_API}${path}`, {
        method: init?.method ?? "GET",
        headers: {
            Authorization: `Bearer ${token}`,
            Accept: "application/vnd.github+json",
            "X-GitHub-Api-Version": "2022-11-28",
            "User-Agent": "i18n-translator-relay",
            ...(init ? { "Content-Type": "application/json" } : {}),
        },
        body: init ? JSON.stringify(init.body) : undefined,
    });

    if (!response.ok) {
        const text = await response.text().catch(() => "");
        throw new Error(`${path} -> HTTP ${response.status}: ${text.slice(0, 300)}`);
    }
    return response.json();
}

function toBase64Utf8(str: string): string {
    const bytes = new TextEncoder().encode(str);
    let binary = "";
    for (const b of bytes) binary += String.fromCharCode(b);
    return btoa(binary);
}

function sanitizeNote(note: string | undefined): string {
    if (!note) return "";
    return note.replace(/[\r\n]+/g, " ").trim().slice(0, 100);
}

function json(data: unknown, status = 200): Response {
    return new Response(JSON.stringify(data), {
        status,
        headers: { "Content-Type": "application/json" },
    });
}
