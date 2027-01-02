# Website

`site/` holds the pages of https://lazycontrol.veasy.vn. They are plain files without a build step. A Cloudflare Worker named `lazycontrol` serves them as static assets, without code of its own.

| File | Use |
|---|---|
| `wrangler.jsonc` | Name of the Worker, its domain and the folder with the pages |
| `site/_headers` | Headers of every page. The content security policy allows scripts, styles, pictures and fonts from the site itself only, and nothing written inside a page. `no-transform` keeps Cloudflare from adding scripts of its own. Files under `/seq/` and `/fonts/` may be cached for a year |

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

## The moving picture of the home page

The top of the home page is a sequence of rendered pictures that moves while the visitor scrolls. `site/journey.js` draws it, and the headings and the text over it are ordinary HTML. Without JavaScript, with a data saver, on a device with very little memory, or when the system asks for less motion, the page shows six still pictures instead. A browser that cannot read AVIF also gets the still pictures, as JPEG.

| File | Use |
|---|---|
| `site/seq/<name>/d` and `p` | The pictures for wide and for tall screens, as AVIF |
| `site/seq/<name>/still` | The six still pictures, as AVIF and as JPEG |
| `site/seq/<name>/data.js` | Size and number of the pictures, and where the words and the text stand |
| `site/fonts` | Be Vietnam Pro, under the SIL Open Font License (`OFL.txt`) |

`<name>` is a hash of the pictures. They are cached for a year, so new pictures need a new folder, and both home pages have to point to it. The large English words (`.word`) are HTML that the script sets to the size they had in the render; the Vietnamese page shows them too, as decoration, and its headings and text are Vietnamese.

The pictures are rendered with Blender and are not built in this repository.

## On the day of a release

The home pages lead to the download page and say nothing about versions themselves. Change these places:

- `site/download/index.html` and `site/vi/download/index.html`: the title, the table and the links.
- The notice "Nothing is released yet" on `site/index.html` and `site/vi/index.html`.
