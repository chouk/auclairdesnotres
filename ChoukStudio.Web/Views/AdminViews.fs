/// Admin area views (French only, noindex, architecture §5.4). Plain HTML forms,
/// no JavaScript required (ordering uses up/down buttons instead of drag and drop).
module ChoukStudio.Web.Views.AdminViews

open System
open Giraffe.ViewEngine
open ChoukStudio.Domain
open ChoukStudio.Data
open ChoukStudio.Web
module L = ChoukStudio.Web.I18n
open ChoukStudio.Web.Views.ViewModel

type AdminCtx =
    { CsrfField: string
      CsrfToken: string
      Flash: string option
      ImageUrl: string -> int -> string -> string
      Settings: Settings.AppSettings }

let private aria name value = attr ("aria-" + name) value

let csrf (ac: AdminCtx) =
    input [ _type "hidden"; _name ac.CsrfField; _value ac.CsrfToken ]

let private postButton (ac: AdminCtx) (action: string) (label: string) (cls: string) =
    form [ _method "post"; _action action; _class "inline-form" ] [ csrf ac; button [ _type "submit"; _class ("btn " + cls) ] [ str label ] ]

let private dateValue (d: DateOnly option) =
    d |> Option.map (fun d -> d.ToString("yyyy-MM-dd")) |> Option.defaultValue ""

let thumb (ac: AdminCtx) (row: ImageRow) =
    let w = ImageRow.variants row |> List.head

    img [ _src (ac.ImageUrl row.StorageKey w ".webp")
          _alt (if row.AltFr = "" then "Image sans texte alternatif" else row.AltFr)
          attr "width" "160"
          attr "height" (string (160 * row.Height / max 1 row.Width))
          _class "admin-thumb"
          attr "loading" "lazy" ]

let layout (ac: AdminCtx) (pageTitle: string) (authenticated: bool) (content: XmlNode list) =
    html [ _lang "fr-CA" ] [
        head [] [
            meta [ _charset "utf-8" ]
            meta [ _name "viewport"; _content "width=device-width, initial-scale=1" ]
            meta [ _name "robots"; _content "noindex, nofollow" ]
            title [] [ str (pageTitle + " | Admin Chouk Studio") ]
            link [ _rel "icon"; _href "/img/favicon.svg"; _type "image/svg+xml" ]
            link [ _rel "stylesheet"; _href (Assets.url "/css/fonts.css") ]
            link [ _rel "stylesheet"; _href (Assets.url "/css/tokens.css") ]
            link [ _rel "stylesheet"; _href (Assets.url "/css/admin.css") ]
        ]
        body [ _class "admin" ] [
            a [ _class "skip-link"; _href "#contenu" ] [ str "Aller au contenu" ]
            header [ _class "admin-header" ] [
                a [ _href "/admin"; _class "admin-header__brand" ] [
                    img [ _src "/img/logo-monogram-encre.svg"; _alt ""; attr "width" "26"; attr "height" "26" ]
                    span [] [ str "Chouk Studio · Admin" ]
                ]
                if authenticated then
                    nav [ aria "label" "Administration" ] [
                        ul [ _class "admin-nav" ] [
                            li [] [ a [ _href "/admin/demandes" ] [ str "Demandes" ] ]
                            li [] [ a [ _href "/admin/histoires" ] [ str "Histoires" ] ]
                            li [] [ a [ _href "/admin/temoignages" ] [ str "Témoignages" ] ]
                            li [] [ a [ _href "/admin/tarifs" ] [ str "Tarifs" ] ]
                            li [] [ a [ _href "/admin/images-du-site" ] [ str "Images du site" ] ]
                            li [] [ a [ _href "/" ] [ str "Voir le site" ] ]
                            li [] [ postButton ac "/admin/deconnexion" "Déconnexion" "btn--link" ]
                        ]
                    ]
            ]
            main [ _id "contenu"; _tabindex "-1"; _class "admin-main" ] [
                yield!
                    (match ac.Flash with
                     | Some message -> [ div [ _class "flash"; attr "role" "status" ] [ str message ] ]
                     | None -> [])
                    @ [ h1 [] [ str pageTitle ] ]
                    @ content
            ]
        ]
    ]

// ---------------------------------------------------------------- Login

let login (ac: AdminCtx) (email: string) (error: string option) =
    layout ac "Connexion" false [
        form [ _method "post"; _action "/admin/connexion"; _class "admin-form admin-form--narrow" ] [
            csrf ac
            match error with
            | Some e -> div [ _class "form-error"; attr "role" "alert" ] [ str e ]
            | None -> ()
            div [ _class "admin-field" ] [
                label [ _for "email" ] [ str "Courriel" ]
                input [ _type "email"; _id "email"; _name "email"; _value email; attr "autocomplete" "username"; attr "required" "required" ]
            ]
            div [ _class "admin-field" ] [
                label [ _for "password" ] [ str "Mot de passe" ]
                input [ _type "password"; _id "password"; _name "password"; attr "autocomplete" "current-password"; attr "required" "required" ]
            ]
            button [ _type "submit"; _class "btn btn--primary" ] [ str "Se connecter" ]
        ]
    ]

// ---------------------------------------------------------------- Requests

let private statusFilterLink (current: RequestStatus option) (target: RequestStatus option) label =
    let href =
        match target with
        | Some s -> "/admin/demandes?statut=" + RequestStatus.code s
        | None -> "/admin/demandes"

    li [] [
        if current = target then
            a [ _href href; aria "current" "page"; _class "is-active" ] [ str label ]
        else
            a [ _href href ] [ str label ]
    ]

let requestsList (ac: AdminCtx) (rows: BookingRequestRow list) (filter: RequestStatus option) (unanswered: int) =
    layout ac "Demandes de séance" true [
        if unanswered > 0 then
            div [ _class "alert" ] [
                strong [] [ str (sprintf "%d demande%s sans réponse depuis plus de 48 h." unanswered (if unanswered > 1 then "s" else "")) ]
                str " "
                a [ _href "/admin/demandes?statut=new" ] [ str "Voir les nouvelles demandes" ]
            ]
        nav [ aria "label" "Filtrer par statut" ] [
            ul [ _class "admin-filters" ] [
                statusFilterLink filter None "Toutes"
                for s in RequestStatus.all do statusFilterLink filter (Some s) (L.statusLabel s)
            ]
        ]
        p [] [ a [ _href "/admin/demandes/export.csv"; _class "btn" ] [ str "Exporter en CSV" ] ]
        if List.isEmpty rows then
            p [] [ str "Aucune demande pour ce filtre." ]
        else
            table [ _class "admin-table" ] [
                thead [] [
                    tr [] [
                        th [ attr "scope" "col" ] [ str "Reçue le" ]
                        th [ attr "scope" "col" ] [ str "Nom" ]
                        th [ attr "scope" "col" ] [ str "Type" ]
                        th [ attr "scope" "col" ] [ str "Période" ]
                        th [ attr "scope" "col" ] [ str "Langue" ]
                        th [ attr "scope" "col" ] [ str "Statut" ]
                    ]
                ]
                tbody [] [
                    for r in rows do
                        tr [] [
                            td [] [ str (L.localDateTime r.ReceivedAt) ]
                            td [] [ a [ _href (sprintf "/admin/demandes/%d" r.Id) ] [ str r.FullName ] ]
                            td [] [ str (L.labelOf (L.sessionTypeOptions Fr) (Some r.SessionType)) ]
                            td [] [ str r.PreferredPeriod ]
                            td [] [ str (r.Lang.ToUpperInvariant()) ]
                            td [] [
                                span [ _class ("status status--" + r.Status) ] [ str (L.statusLabel (BookingRequestRow.status r)) ]
                                if r.AnonymizedAt.IsSome then span [ _class "muted" ] [ str " (anonymisée)" ]
                            ]
                        ]
                ]
            ]
    ]

let requestDetail (ac: AdminCtx) (r: BookingRequestRow) =
    let lang = BookingRequestRow.lang r
    let opt = Option.defaultValue "—"

    let mailSubject =
        match lang with
        | Fr -> "Votre demande de séance — Chouk Studio"
        | En -> "Your session request — Chouk Studio"

    let firstName = r.FullName.Split(' ').[0]

    let mailBody =
        match lang with
        | Fr -> sprintf "Bonjour %s,\n\nMerci pour votre demande de séance.\n\n" firstName
        | En -> sprintf "Hello %s,\n\nThank you for your session request.\n\n" firstName

    let mailto =
        sprintf "mailto:%s?subject=%s&body=%s" r.Email (Uri.EscapeDataString mailSubject) (Uri.EscapeDataString mailBody)

    let row label value =
        tr [] [ th [ attr "scope" "row" ] [ str label ]; td [] [ str value ] ]

    layout ac (sprintf "Demande n° %d — %s" r.Id r.FullName) true [
        p [] [ a [ _href "/admin/demandes" ] [ str "← Retour à la liste" ] ]
        if r.AnonymizedAt.IsNone && r.Email <> "" then
            p [] [ a [ _href mailto; _class "btn btn--primary" ] [ str (sprintf "Répondre par courriel (%s)" (if lang = Fr then "en français" else "en anglais")) ] ]
        table [ _class "admin-table admin-table--detail" ] [
            tbody [] [
                row "Reçue le" (L.localDateTime r.ReceivedAt)
                row "Courriel" r.Email
                row "Téléphone" (opt r.Phone)
                row "Type de séance" (L.labelOf (L.sessionTypeOptions Fr) (Some r.SessionType))
                row "Personnes" (opt r.PeopleCount)
                row "Période souhaitée" r.PreferredPeriod
                row "Moment préféré" (L.labelOf (L.momentOptions Fr) r.PreferredMoment)
                row "Lieu envisagé" (L.labelOf (L.locationOptions Fr) r.LocationType)
                row "Précision sur le lieu" (opt r.LocationDetail)
                row "Budget" (L.labelOf (L.budgetOptions Fr) r.BudgetRange)
                row "Source" (L.labelOf (L.sourceOptions Fr) r.Source)
                row "Langue du client" (if lang = Fr then "Français" else "Anglais")
                row "Consentement" (sprintf "%s (politique %s)" (L.localDateTime r.ConsentAt) r.ConsentPolicyVersion)
                row "Statut modifié le" (L.localDateTime r.StatusChangedAt)
            ]
        ]
        h2 [] [ str "Message" ]
        div [ _class "message-box" ] [ p [] [ str r.Message ] ]
        h2 [] [ str "Suivi" ]
        form [ _method "post"; _action (sprintf "/admin/demandes/%d" r.Id); _class "admin-form" ] [
            csrf ac
            div [ _class "admin-field" ] [
                label [ _for "status" ] [ str "Statut" ]
                select [ _id "status"; _name "status" ] [
                    for s in RequestStatus.all do
                        option ([ _value (RequestStatus.code s) ] @ (if RequestStatus.code s = r.Status then [ attr "selected" "selected" ] else [])) [ str (L.statusLabel s) ]
                ]
            ]
            div [ _class "admin-field" ] [
                label [ _for "notes" ] [ str "Notes internes (jamais visibles par le client)" ]
                textarea [ _id "notes"; _name "notes"; attr "rows" "5" ] [ str r.InternalNotes ]
            ]
            button [ _type "submit"; _class "btn btn--primary" ] [ str "Enregistrer" ]
        ]
        h2 [] [ str "Droit à l’effacement" ]
        form [ _method "post"; _action (sprintf "/admin/demandes/%d/supprimer" r.Id); _class "admin-form danger-zone" ] [
            csrf ac
            div [ _class "admin-check" ] [
                input [ _type "checkbox"; _id "confirm"; _name "confirm"; _value "yes"; attr "required" "required" ]
                label [ _for "confirm" ] [ str "Je confirme la suppression définitive de cette demande (irréversible)." ]
            ]
            button [ _type "submit"; _class "btn btn--danger" ] [ str "Supprimer définitivement" ]
        ]
    ]

// ---------------------------------------------------------------- Stories

let storiesList (ac: AdminCtx) (rows: StoryRow list) =
    layout ac "Histoires (portfolio)" true [
        p [] [ a [ _href "/admin/histoires/ajouter"; _class "btn btn--primary" ] [ str "Ajouter une histoire" ] ]
        if List.isEmpty rows then
            p [] [ str "Aucune histoire pour l’instant." ]
        else
            table [ _class "admin-table" ] [
                thead [] [
                    tr [] [
                        th [ attr "scope" "col" ] [ str "Ordre" ]
                        th [ attr "scope" "col" ] [ str "N°" ]
                        th [ attr "scope" "col" ] [ str "Titre" ]
                        th [ attr "scope" "col" ] [ str "Catégorie" ]
                        th [ attr "scope" "col" ] [ str "État" ]
                    ]
                ]
                tbody [] [
                    for (i, s) in List.indexed rows do
                        tr [] [
                            td [ _class "order-cell" ] [
                                if i > 0 then postButton ac (sprintf "/admin/histoires/%d/monter" s.Id) "↑ Monter" "btn--small"
                                if i < rows.Length - 1 then postButton ac (sprintf "/admin/histoires/%d/descendre" s.Id) "↓ Descendre" "btn--small"
                            ]
                            td [] [ str (s.Numero |> Option.map (fun n -> n.ToString "00") |> Option.defaultValue "—") ]
                            td [] [ a [ _href (sprintf "/admin/histoires/%d/modifier" s.Id) ] [ str s.TitleFr ] ]
                            td [] [ str (L.categoryName Fr (StoryRow.category s)) ]
                            td [] [
                                str (if s.IsPublished then "Publiée" else "Brouillon")
                                if s.IsFeatured then str " · en vedette"
                            ]
                        ]
                ]
            ]
    ]

let private field (id: string) (labelText: string) (input': XmlNode) (help: string option) =
    div [ _class "admin-field" ] [
        label [ _for id ] [ str labelText ]
        input'
        match help with
        | Some h -> p [ _class "help" ] [ str h ]
        | None -> ()
    ]

let private textInput name' value' required' =
    input ([ _type "text"; _id name'; _name name'; _value value' ] @ (if required' then [ attr "required" "required" ] else []))

let publishErrorText =
    function
    | MissingTitle -> "Titre FR et EN obligatoires."
    | MissingSlug -> "Adresse (slug) FR et EN obligatoire."
    | MissingCover -> "Choisir une image de couverture."
    | MissingClientConsent -> "Indiquer la date de l’autorisation écrite des clients."
    | NoImages -> "Ajouter au moins une image."
    | ImageWithoutAltText id -> sprintf "L’image n° %d n’a pas de texte alternatif FR et EN." id

let storyForm (ac: AdminCtx) (story: StoryRow option) (draft: StoryRow option) (images: ImageRow list) (publishCheck: Result<unit, PublishError list> option) (errors: string list) =
    let src = draft |> Option.orElse story
    let v f = src |> Option.map f |> Option.defaultValue ""
    let action = match story with Some s -> sprintf "/admin/histoires/%d/modifier" s.Id | None -> "/admin/histoires/ajouter"
    let title' = match story with Some s -> sprintf "Modifier : %s" s.TitleFr | None -> "Nouvelle histoire"

    layout ac title' true [
        p [] [ a [ _href "/admin/histoires" ] [ str "← Retour aux histoires" ] ]
        if not (List.isEmpty errors) then
            div [ _class "form-error"; attr "role" "alert" ] [ ul [] [ for e in errors do li [] [ str e ] ] ]

        match story with
        | Some s ->
            section [ _class "admin-panel" ] [
                h2 [] [ str "Publication" ]
                p [] [
                    str (if s.IsPublished then "Publiée" else "Brouillon (non visible sur le site)")
                    match s.Numero with
                    | Some n -> str (sprintf " · N° %s (définitif)" (n.ToString "00"))
                    | None -> str " · aucun numéro attribué (attribué à la première publication)"
                ]
                match publishCheck with
                | Some(Error errs) when not s.IsPublished ->
                    div [ _class "alert" ] [
                        p [] [ strong [] [ str "Publication impossible pour l’instant :" ] ]
                        ul [] [ for e in errs do li [] [ str (publishErrorText e) ] ]
                    ]
                | _ -> ()
                div [ _class "button-row" ] [
                    if s.IsPublished then
                        postButton ac (sprintf "/admin/histoires/%d/depublier" s.Id) "Dépublier" ""
                        postButton ac (sprintf "/admin/histoires/%d/vedette" s.Id) (if s.IsFeatured then "Retirer de l’accueil" else "Mettre en vedette sur l’accueil") ""
                        a [ _href (Routes.path Fr (Routes.Story(StoryRow.category s, s.SlugFr))); _class "btn" ] [ str "Voir sur le site" ]
                    else
                        postButton ac (sprintf "/admin/histoires/%d/publier" s.Id) "Publier" "btn--primary"
                    if s.Numero.IsNone then
                        form [ _method "post"; _action (sprintf "/admin/histoires/%d/supprimer" s.Id); _class "inline-form" ] [
                            csrf ac
                            button [ _type "submit"; _class "btn btn--danger" ] [ str "Supprimer ce brouillon" ]
                        ]
                ]
            ]
        | None -> ()

        form [ _method "post"; _action action; _class "admin-form" ] [
            csrf ac
            div [ _class "admin-field" ] [
                label [ _for "category" ] [ str "Catégorie" ]
                select [ _id "category"; _name "category" ] [
                    for c in SessionCategory.all do
                        let code = SessionCategory.code c
                        option ([ _value code ] @ (if v (fun s -> s.CategoryCode) = code then [ attr "selected" "selected" ] else [])) [ str (L.categoryName Fr c) ]
                ]
            ]
            div [ _class "admin-cols" ] [
                field "titleFr" "Titre (français)" (textInput "titleFr" (v (fun s -> s.TitleFr)) true) None
                field "titleEn" "Titre (anglais)" (textInput "titleEn" (v (fun s -> s.TitleEn)) true) None
                field "slugFr" "Adresse FR (slug)" (textInput "slugFr" (v (fun s -> s.SlugFr)) false) (Some "Laisser vide pour la générer à partir du titre.")
                field "slugEn" "Adresse EN (slug)" (textInput "slugEn" (v (fun s -> s.SlugEn)) false) (Some "Laisser vide pour la générer à partir du titre.")
                field "bodyFr" "Texte (français, 2 à 5 phrases)" (textarea [ _id "bodyFr"; _name "bodyFr"; attr "rows" "6" ] [ str (v (fun s -> s.BodyFr)) ]) (Some "Une ligne vide sépare deux paragraphes.")
                field "bodyEn" "Texte (anglais)" (textarea [ _id "bodyEn"; _name "bodyEn"; attr "rows" "6" ] [ str (v (fun s -> s.BodyEn)) ]) None
            ]
            div [ _class "admin-cols" ] [
                field "location" "Lieu (ex. : Mile End)" (textInput "location" (v (fun s -> s.Location)) false) None
                field "sessionDate" "Date de la séance" (input [ _type "date"; _id "sessionDate"; _name "sessionDate"; _value (src |> Option.bind (fun s -> s.SessionDate) |> dateValue) ]) None
                field
                    "consentOn"
                    "Date de l’autorisation écrite des clients"
                    (input [ _type "date"; _id "consentOn"; _name "consentOn"; _value (src |> Option.bind (fun s -> s.ClientConsentOn) |> dateValue) ])
                    (Some "Obligatoire pour publier (Loi 25, images d’enfants). L’autorisation elle-même est conservée hors du site.")
            ]
            tag "details" [] [
                tag "summary" [] [ str "Référencement (facultatif)" ]
                div [ _class "admin-cols" ] [
                    field "metaTitleFr" "Titre SEO (FR)" (textInput "metaTitleFr" (src |> Option.bind (fun s -> s.MetaTitleFr) |> Option.defaultValue "") false) None
                    field "metaTitleEn" "Titre SEO (EN)" (textInput "metaTitleEn" (src |> Option.bind (fun s -> s.MetaTitleEn) |> Option.defaultValue "") false) None
                    field "metaDescriptionFr" "Description SEO (FR)" (textInput "metaDescriptionFr" (src |> Option.bind (fun s -> s.MetaDescriptionFr) |> Option.defaultValue "") false) None
                    field "metaDescriptionEn" "Description SEO (EN)" (textInput "metaDescriptionEn" (src |> Option.bind (fun s -> s.MetaDescriptionEn) |> Option.defaultValue "") false) None
                ]
            ]
            button [ _type "submit"; _class "btn btn--primary" ] [ str "Enregistrer" ]
        ]

        match story with
        | Some s ->
            section [ _class "admin-panel" ] [
                h2 [] [ str (sprintf "Images (%d)" images.Length) ]
                form [ _method "post"; _action (sprintf "/admin/histoires/%d/images" s.Id); attr "enctype" "multipart/form-data"; _class "admin-form upload-form" ] [
                    csrf ac
                    div [ _class "admin-field" ] [
                        label [ _for "files" ] [ str "Téléverser des images (JPEG, PNG ou WebP, 20 fichiers et 30 Mo par fichier au maximum)" ]
                        input [ _type "file"; _id "files"; _name "files"; attr "multiple" "multiple"; attr "accept" "image/jpeg,image/png,image/webp"; attr "required" "required" ]
                    ]
                    p [ _class "help" ] [ str "Les métadonnées (dont la position GPS) sont supprimées automatiquement. Ajoutez ensuite les textes alternatifs FR et EN : ils décrivent le moment, sans prénom d’enfant." ]
                    button [ _type "submit"; _class "btn btn--primary" ] [ str "Téléverser" ]
                ]
                if not images.IsEmpty then
                    form [ _id "image-texts"; _method "post"; _action (sprintf "/admin/histoires/%d/images/textes" s.Id); _class "button-row" ] [
                        csrf ac
                        button [ _type "submit"; _class "btn btn--primary" ] [ str "Enregistrer tous les textes" ]
                    ]
                ul [ _class "image-list" ] [
                    for (i, img') in List.indexed images do
                        li [ _class "image-item" ] [
                            thumb ac img'
                            div [ _class "image-item__body" ] [
                                p [ _class "muted" ] [
                                    str (sprintf "Image n° %d · %d × %d px · %s" img'.Id img'.Width img'.Height (if ImageRow.isLandscape img' then "horizontale (3:2)" else "verticale (4:5)"))
                                    if s.CoverImageId = Some img'.Id then strong [] [ str " · couverture" ]
                                ]
                                // Inputs belong to the shared "image-texts" form (HTML form attribute),
                                // so one click saves every image; the per-image buttons below keep their own forms.
                                div [ _class "admin-form" ] [
                                    field (sprintf "altFr-%d" img'.Id) "Texte alternatif (français)" (input [ _type "text"; _id (sprintf "altFr-%d" img'.Id); _name (sprintf "altFr-%d" img'.Id); _value img'.AltFr; attr "form" "image-texts" ]) None
                                    field (sprintf "altEn-%d" img'.Id) "Texte alternatif (anglais)" (input [ _type "text"; _id (sprintf "altEn-%d" img'.Id); _name (sprintf "altEn-%d" img'.Id); _value img'.AltEn; attr "form" "image-texts" ]) None
                                    div [ _class "admin-check" ] [
                                        input ([ _type "checkbox"; _id (sprintf "bw-%d" img'.Id); _name (sprintf "bw-%d" img'.Id); _value "true"; attr "form" "image-texts" ] @ (if img'.IsBlackWhite then [ attr "checked" "checked" ] else []))
                                        label [ _for (sprintf "bw-%d" img'.Id) ] [ str "Noir et blanc" ]
                                    ]
                                ]
                                div [ _class "button-row" ] [
                                    if s.CoverImageId <> Some img'.Id then postButton ac (sprintf "/admin/histoires/%d/couverture/%d" s.Id img'.Id) "Définir comme couverture" "btn--small"
                                    if i > 0 then postButton ac (sprintf "/admin/images/%d/monter" img'.Id) "↑ Monter" "btn--small"
                                    if i < images.Length - 1 then postButton ac (sprintf "/admin/images/%d/descendre" img'.Id) "↓ Descendre" "btn--small"
                                    postButton ac (sprintf "/admin/images/%d/supprimer" img'.Id) "Supprimer" "btn--small btn--danger"
                                ]
                            ]
                        ]
                ]
                if not images.IsEmpty then
                    div [ _class "button-row" ] [
                        button [ _type "submit"; _class "btn btn--primary"; attr "form" "image-texts" ] [ str "Enregistrer tous les textes" ]
                    ]
            ]
        | None -> ()
    ]

// ---------------------------------------------------------------- Testimonials

let testimonialsList (ac: AdminCtx) (rows: TestimonialRow list) =
    layout ac "Témoignages" true [
        p [] [ str "La section Témoignages reste masquée sur le site tant qu’aucun témoignage n’est publié avec une date d’autorisation." ]
        p [] [ a [ _href "/admin/temoignages/ajouter"; _class "btn btn--primary" ] [ str "Ajouter un témoignage" ] ]
        table [ _class "admin-table" ] [
            thead [] [ tr [] [ th [ attr "scope" "col" ] [ str "Auteur" ]; th [ attr "scope" "col" ] [ str "Type" ]; th [ attr "scope" "col" ] [ str "État" ] ] ]
            tbody [] [
                for t in rows do
                    tr [] [
                        td [] [ a [ _href (sprintf "/admin/temoignages/%d/modifier" t.Id) ] [ str t.AuthorName ] ]
                        td [] [ str (t.CategoryCode |> Option.bind SessionCategory.tryParseCode |> Option.map (L.categoryName Fr) |> Option.defaultValue "Général") ]
                        td [] [ str (if t.IsPublished then "Publié" else "Non publié") ]
                    ]
            ]
        ]
    ]

let testimonialForm (ac: AdminCtx) (t: TestimonialRow option) (photo: ImageRow option) (errors: string list) =
    let action = match t with Some x -> sprintf "/admin/temoignages/%d/modifier" x.Id | None -> "/admin/temoignages/ajouter"
    let code = t |> Option.bind (fun x -> x.CategoryCode) |> Option.defaultValue ""

    layout ac (if t.IsSome then "Modifier le témoignage" else "Nouveau témoignage") true [
        p [] [ a [ _href "/admin/temoignages" ] [ str "← Retour aux témoignages" ] ]
        if not (List.isEmpty errors) then div [ _class "form-error"; attr "role" "alert" ] [ ul [] [ for e in errors do li [] [ str e ] ] ]
        form [ _method "post"; _action action; _class "admin-form" ] [
            csrf ac
            field "author" "Nom ou prénom affiché" (textInput "author" (t |> Option.map (fun x -> x.AuthorName) |> Option.defaultValue "") true) None
            div [ _class "admin-field" ] [
                label [ _for "category" ] [ str "Type de séance" ]
                select [ _id "category"; _name "category" ] [
                    option ([ _value "" ] @ (if code = "" then [ attr "selected" "selected" ] else [])) [ str "Général" ]
                    for c in SessionCategory.all do
                        option ([ _value (SessionCategory.code c) ] @ (if code = SessionCategory.code c then [ attr "selected" "selected" ] else [])) [ str (L.categoryName Fr c) ]
                ]
            ]
            div [ _class "admin-cols" ] [
                field "quoteFr" "Citation (français, 60 mots environ)" (textarea [ _id "quoteFr"; _name "quoteFr"; attr "rows" "5"; attr "required" "required" ] [ str (t |> Option.map (fun x -> x.QuoteFr) |> Option.defaultValue "") ]) None
                field "quoteEn" "Citation (anglais)" (textarea [ _id "quoteEn"; _name "quoteEn"; attr "rows" "5"; attr "required" "required" ] [ str (t |> Option.map (fun x -> x.QuoteEn) |> Option.defaultValue "") ]) None
            ]
            field "consentOn" "Date de l’autorisation écrite" (input [ _type "date"; _id "consentOn"; _name "consentOn"; _value (t |> Option.bind (fun x -> x.ClientConsentOn) |> dateValue) ]) (Some "Obligatoire pour que le témoignage s’affiche.")
            field "sortOrder" "Ordre d’affichage" (input [ _type "number"; _id "sortOrder"; _name "sortOrder"; _value (t |> Option.map (fun x -> string x.SortOrder) |> Option.defaultValue "0") ]) None
            div [ _class "admin-check" ] [
                input ([ _type "checkbox"; _id "published"; _name "published"; _value "true" ] @ (if t |> Option.exists (fun x -> x.IsPublished) then [ attr "checked" "checked" ] else []))
                label [ _for "published" ] [ str "Publié" ]
            ]
            button [ _type "submit"; _class "btn btn--primary" ] [ str "Enregistrer" ]
        ]
        match t with
        | Some x ->
            section [ _class "admin-panel" ] [
                h2 [] [ str "Photo (facultative, format 4:5)" ]
                match photo with
                | Some p -> thumb ac p
                | None -> p [] [ str "Aucune photo." ]
                form [ _method "post"; _action (sprintf "/admin/temoignages/%d/photo" x.Id); attr "enctype" "multipart/form-data"; _class "admin-form" ] [
                    csrf ac
                    field "file" "Image (JPEG, PNG ou WebP)" (input [ _type "file"; _id "file"; _name "file"; attr "accept" "image/jpeg,image/png,image/webp"; attr "required" "required" ]) None
                    field "altFr" "Texte alternatif (français)" (textInput "altFr" (photo |> Option.map (fun p -> p.AltFr) |> Option.defaultValue "") true) None
                    field "altEn" "Texte alternatif (anglais)" (textInput "altEn" (photo |> Option.map (fun p -> p.AltEn) |> Option.defaultValue "") true) None
                    button [ _type "submit"; _class "btn" ] [ str "Téléverser la photo" ]
                ]
                h2 [] [ str "Supprimer" ]
                postButton ac (sprintf "/admin/temoignages/%d/supprimer" x.Id) "Supprimer ce témoignage" "btn--danger"
            ]
        | None -> ()
    ]

// ---------------------------------------------------------------- Prices

let prices (ac: AdminCtx) (rows: PriceRow list) (provisional: bool) =
    let cents (r: PriceRow) =
        r.PriceFromCents |> Option.map (fun c -> string (c / 100)) |> Option.defaultValue ""

    let optInt (v: int option) = v |> Option.map string |> Option.defaultValue ""

    layout ac "Tarifs « à partir de »" true [
        if provisional then
            div [ _class "alert" ] [
                strong [] [ str "Prix provisoires." ]
                str " Les montants actuels ont été saisis à titre indicatif pendant le développement. Vérifiez-les puis cochez « Prix validés » pour retirer cet avertissement."
            ]
        for r in rows do
            section [ _class "admin-panel" ] [
                h2 [] [ str r.NameFr ]
                form [ _method "post"; _action "/admin/tarifs"; _class "admin-form" ] [
                    csrf ac
                    input [ _type "hidden"; _name "category"; _value r.CategoryCode ]
                    div [ _class "admin-cols admin-cols--4" ] [
                        field ("price-" + r.CategoryCode) "Prix à partir de ($ CA, sans taxes)" (input [ _type "number"; attr "min" "0"; _id ("price-" + r.CategoryCode); _name "price"; _value (cents r); attr "required" "required" ]) None
                        field ("duration-" + r.CategoryCode) "Durée (minutes)" (input [ _type "number"; attr "min" "0"; _id ("duration-" + r.CategoryCode); _name "duration"; _value (optInt r.DurationMinutes) ]) None
                        field ("images-" + r.CategoryCode) "Nombre d’images" (input [ _type "number"; attr "min" "0"; _id ("images-" + r.CategoryCode); _name "images"; _value (optInt r.ImageCount) ]) None
                        field ("days-" + r.CategoryCode) "Délai de livraison (jours)" (input [ _type "number"; attr "min" "0"; _id ("days-" + r.CategoryCode); _name "days"; _value (optInt r.DeliveryDays) ]) None
                    ]
                    div [ _class "admin-cols" ] [
                        field ("inclFr-" + r.CategoryCode) "Inclusions (français, une par ligne)" (textarea [ _id ("inclFr-" + r.CategoryCode); _name "inclusionsFr"; attr "rows" "4" ] [ str (defaultArg r.InclusionsFr "") ]) None
                        field ("inclEn-" + r.CategoryCode) "Inclusions (anglais, une par ligne)" (textarea [ _id ("inclEn-" + r.CategoryCode); _name "inclusionsEn"; attr "rows" "4" ] [ str (defaultArg r.InclusionsEn "") ]) None
                    ]
                    div [ _class "admin-check" ] [
                        input ([ _type "checkbox"; _id ("active-" + r.CategoryCode); _name "active"; _value "true" ] @ (if r.IsActive <> Some false then [ attr "checked" "checked" ] else []))
                        label [ _for ("active-" + r.CategoryCode) ] [ str "Afficher ce prix sur le site" ]
                    ]
                    button [ _type "submit"; _class "btn btn--primary" ] [ str "Enregistrer" ]
                ]
            ]
        if provisional then
            form [ _method "post"; _action "/admin/tarifs/valider"; _class "admin-form" ] [
                csrf ac
                button [ _type "submit"; _class "btn" ] [ str "Prix validés : retirer l’avertissement" ]
            ]
    ]

// ---------------------------------------------------------------- Site images

let siteImageSlots =
    [ SiteSettings.heroLeft, "Accueil : ouverture, image de gauche (4:5)", "Sur mobile, seule cette image est affichée."
      SiteSettings.heroRight, "Accueil : ouverture, image de droite (4:5)", "Affichée à partir de 768 px de large."
      SiteSettings.aboutPortrait, "À propos : portrait du photographe (4:5)", ""
      SiteSettings.menuPhoto, "Menu plein écran : photo verticale (4:5)", "Décorative : aucun texte alternatif n’est lu."
      SiteSettings.finalBanner, "Bandeau final (21:9, recadré en 4:5 sur mobile)", "Un texte clair est posé dessus : préférer une zone calme." ]
    @ [ for (n, step) in [ 1, "Votre demande"; 2, "On en parle"; 3, "La séance"; 4, "Votre galerie" ] ->
            SiteSettings.processStep n,
            sprintf "Accueil : « Comment ça se passe », carte %d — %s (4:5)" n step,
            "Sans image, une photo d’une séance récente est utilisée." ]

let siteImages (ac: AdminCtx) (current: Map<string, ImageRow>) =
    layout ac "Images du site" true [
        p [] [ str "Sans image, un aplat neutre portant la mention « Photo à venir » est affiché. Sur l’accueil, les couvertures des histoires en vedette servent de solution de repli." ]
        for (key, label', help) in siteImageSlots do
            section [ _class "admin-panel" ] [
                h2 [] [ str label' ]
                if help <> "" then p [ _class "help" ] [ str help ]
                match current |> Map.tryFind key with
                | Some img' ->
                    thumb ac img'
                    p [ _class "muted" ] [ str (sprintf "%s / %s" img'.AltFr img'.AltEn) ]
                    postButton ac ("/admin/images-du-site/retirer?slot=" + Uri.EscapeDataString key) "Retirer cette image" "btn--small btn--danger"
                | None -> p [ _class "muted" ] [ str "Aucune image : placeholder affiché." ]
                form [ _method "post"; _action "/admin/images-du-site"; attr "enctype" "multipart/form-data"; _class "admin-form" ] [
                    csrf ac
                    input [ _type "hidden"; _name "slot"; _value key ]
                    field ("file-" + key) "Nouvelle image" (input [ _type "file"; _id ("file-" + key); _name "file"; attr "accept" "image/jpeg,image/png,image/webp"; attr "required" "required" ]) None
                    field ("altFr-" + key) "Texte alternatif (français)" (input [ _type "text"; _id ("altFr-" + key); _name "altFr" ]) None
                    field ("altEn-" + key) "Texte alternatif (anglais)" (input [ _type "text"; _id ("altEn-" + key); _name "altEn" ]) None
                    button [ _type "submit"; _class "btn" ] [ str "Téléverser" ]
                ]
            ]
    ]
