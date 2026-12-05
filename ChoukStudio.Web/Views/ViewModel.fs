/// Shared view context and image view model.
module ChoukStudio.Web.Views.ViewModel

open System
open System.Collections.Concurrent
open System.IO
open System.Security.Cryptography
open ChoukStudio.Domain
open ChoukStudio.Data
open ChoukStudio.Web
open ChoukStudio.Web.I18n

/// Cache busting: "/css/site.css" -> "/css/site.css?v=<sha256 prefix>" so CSS/JS
/// can be served with a one-year immutable Cache-Control.
module Assets =
    let mutable webRoot = ""
    let private cache = ConcurrentDictionary<string, string>()

    /// A missing file is not cached (plain path returned), so a call made before webRoot
    /// is set, or before the file exists, does not pin the unversioned URL for good.
    let url (path: string) =
        match cache.TryGetValue path with
        | true, versioned -> versioned
        | _ ->
            try
                let file = Path.Combine(webRoot, path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar))
                use stream = File.OpenRead file
                let hash = SHA256.HashData(stream)
                cache.GetOrAdd(path, path + "?v=" + Convert.ToHexString(hash).Substring(0, 10).ToLowerInvariant())
            with _ ->
                path

/// An image ready to render (alt text already in the page language).
type Pic =
    { Key: string
      Width: int
      Height: int
      Dominant: string
      Variants: int list
      Alt: string
      IsDemo: bool
      /// AVIF variants exist (images imported or backfilled since migration 0002).
      HasAvif: bool }

module Pic =
    /// Demo placeholders are generated with a "img/demo-" storage key (seed-demo command).
    let isDemoKey (key: string) =
        key.StartsWith("img/demo-", StringComparison.Ordinal)

    let ofRow (lang: Lang) (row: ImageRow) =
        { Key = row.StorageKey
          Width = row.Width
          Height = row.Height
          Dominant = row.DominantColor.Trim()
          Variants = ImageRow.variants row
          Alt =
            match lang with
            | Fr -> row.AltFr
            | En -> row.AltEn
          IsDemo = isDemoKey row.StorageKey
          HasAvif = row.HasAvif }

    let isLandscape (p: Pic) = p.Width > p.Height

/// Everything a view needs besides its own model.
type ViewCtx =
    { Lang: Lang
      T: Texts
      Settings: Settings.AppSettings
      /// storage key -> width -> extension (".avif" | ".webp" | ".jpg") -> public URL
      ImageUrl: string -> int -> string -> string
      /// Site image slots (hero, about, menu, final banner), keyed by SiteSettings keys.
      SiteImages: Map<string, Pic>
      /// Absolute path of the current request (for the canonical URL).
      CurrentPath: string }

module ViewCtx =
    let siteImage key (ctx: ViewCtx) = ctx.SiteImages |> Map.tryFind key

    let absolute (ctx: ViewCtx) (path: string) = ctx.Settings.SiteBaseUrl + path
