# Website

`site/` holds the pages of https://lazycontrol.veasy.vn. They are plain files without a build step. A Cloudflare Worker named `lazycontrol` serves them as static assets, without code of its own.

| File | Use |
|---|---|
| `wrangler.jsonc` | Name of the Worker, its domain and the folder with the pages |
| `site/_headers` | Headers of every page. The content security policy allows no scripts, and `no-transform` keeps Cloudflare from adding its own |

Look at the pages first:

```sh
cd site && python3 -m http.server 8000
```

This does not send the headers. To see whether a page still works with them, run `npx wrangler dev` in the root of the repository.

To publish them, sign in to the Cloudflare account that owns the domain. With more than one account, set `CLOUDFLARE_ACCOUNT_ID` in the shell; it does not belong in `wrangler.jsonc`.

```sh
npx wrangler deploy --dry-run
npx wrangler deploy
curl -sI https://lazycontrol.veasy.vn/ | grep -i content-security-policy
```

Publishing is not part of CI.
