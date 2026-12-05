/// Demo content (architecture §17.7: never in the migrations). Six stories with
/// neutral placeholders ("Photo à venir"), the site image slots, provisional
/// "from" prices and one UNPUBLISHED example testimonial. Placeholders go through
/// the real NetVips pipeline, with a "img/demo-" storage key so they are
/// recognizable and removable (`remove-demo`).
module ChoukStudio.Web.Infrastructure.DemoSeed

open System
open System.IO
open System.Threading
open ChoukStudio.Domain
open ChoukStudio.Data

type private DemoStory =
    { Category: string
      TitleFr: string
      TitleEn: string
      BodyFr: string
      BodyEn: string
      Location: string
      Date: DateOnly
      Featured: bool
      /// (landscape?, alt FR, alt EN) of the intended photos
      Shots: (bool * string * string) list }

let private stories =
    [ { Category = "family"
        TitleFr = "Une fin d’après-midi au parc Maisonneuve"
        TitleEn = "A late afternoon in Maisonneuve Park"
        BodyFr = "Deux enfants, un ballon et la lumière de septembre qui traverse les arbres. On a commencé par une course jusqu’au grand chêne, puis la séance s’est faite toute seule, entre les chatouilles et les pauses collation."
        BodyEn = "Two kids, a ball and September light coming through the trees. We started with a race to the big oak, then the session took care of itself, between tickles and snack breaks."
        Location = "Rosemont"
        Date = DateOnly(2026, 9, 13)
        Featured = true
        Shots =
          [ false, "les enfants courent vers le grand chêne", "the kids race towards the big oak"
            false, "la mère porte le plus jeune sur ses épaules", "the mother carries the youngest on her shoulders"
            true, "la famille marche dans l’allée, de dos, en fin de journée", "the family walks down the path, seen from behind, at the end of the day"
            false, "le père et sa fille rient, front contre front", "father and daughter laughing, foreheads touching"
            false, "une main d’enfant tient une feuille d’érable", "a child’s hand holding a maple leaf"
            true, "pause collation sur une couverture dans l’herbe", "snack break on a blanket in the grass" ] }
      { Category = "family"
        TitleFr = "Dimanche matin à la maison"
        TitleEn = "Sunday morning at home"
        BodyFr = "Une séance à domicile avec un bébé de quatre mois : crêpes, pyjamas et lumière de fenêtre. Rien n’a été rangé pour l’occasion, et c’est très bien comme ça."
        BodyEn = "An at-home session with a four-month-old: pancakes, pyjamas and window light. Nothing was tidied up for the occasion, and that is just fine."
        Location = "Villeray"
        Date = DateOnly(2026, 10, 4)
        Featured = true
        Shots =
          [ false, "le bébé dans les bras de son père, près de la fenêtre", "the baby in her father’s arms, by the window"
            false, "les pieds du bébé dans les mains de sa mère", "the baby’s feet in her mother’s hands"
            true, "la famille sur le lit, dans la lumière du matin", "the family on the bed, in the morning light"
            false, "la grande sœur embrasse le bébé sur le front", "the big sister kisses the baby on the forehead"
            false, "une tasse de café et une pile de crêpes sur la table", "a cup of coffee and a stack of pancakes on the table" ] }
      { Category = "couple"
        TitleFr = "Une soirée au canal de Lachine"
        TitleEn = "An evening on the Lachine Canal"
        BodyFr = "Pour leurs cinq ans ensemble, ils voulaient des photos qui ne ressemblent pas à des photos de mariage. On a longé le canal jusqu’au coucher du soleil, en s’arrêtant là où la lumière était belle."
        BodyEn = "For their fifth anniversary, they wanted photos that would not look like wedding photos. We walked along the canal until sunset, stopping wherever the light was beautiful."
        Location = "Saint-Henri"
        Date = DateOnly(2026, 8, 22)
        Featured = true
        Shots =
          [ false, "le couple marche main dans la main sur la piste cyclable", "the couple walks hand in hand on the bike path"
            false, "elle rit, la tête posée sur son épaule", "she laughs, her head on his shoulder"
            true, "silhouettes du couple devant le canal au coucher du soleil", "silhouettes of the couple by the canal at sunset"
            false, "leurs mains enlacées, en gros plan", "their intertwined hands, close up"
            false, "il la fait tourner sur la passerelle", "he spins her around on the footbridge" ] }
      { Category = "couple"
        TitleFr = "Les ruelles du Plateau sous la première neige"
        TitleEn = "Plateau back alleys in the first snow"
        BodyFr = "Une première neige, deux tuques et un thermos de chocolat chaud. Les escaliers en colimaçon ont servi de décor, et le froid a fait le reste : on se serre naturellement quand il fait moins dix."
        BodyEn = "A first snowfall, two toques and a thermos of hot chocolate. The spiral staircases served as a backdrop, and the cold did the rest: you naturally huddle together at minus ten."
        Location = "Plateau-Mont-Royal"
        Date = DateOnly(2026, 11, 15)
        Featured = false
        Shots =
          [ false, "le couple assis dans un escalier en colimaçon enneigé", "the couple sitting on a snowy spiral staircase"
            true, "la ruelle enneigée, le couple au loin sous un lampadaire", "the snowy alley, the couple in the distance under a streetlight"
            false, "il réchauffe ses mains dans les siennes", "he warms her hands in his"
            false, "flocons sur la tuque, regard complice", "snowflakes on the toque, a knowing look" ] }
      { Category = "portrait"
        TitleFr = "Portrait d’atelier"
        TitleEn = "Studio portrait"
        BodyFr = "Une céramiste dans son atelier, entre les étagères de pièces qui sèchent. Nous avions préparé la séance autour de ses mains et de la lumière de la verrière."
        BodyEn = "A ceramicist in her studio, between shelves of drying pieces. We had planned the session around her hands and the light from the skylight."
        Location = "Mile End"
        Date = DateOnly(2026, 6, 7)
        Featured = true
        Shots =
          [ false, "la céramiste devant ses étagères, regard vers l’objectif", "the ceramicist in front of her shelves, looking at the camera"
            false, "ses mains couvertes d’argile sur le tour", "her clay-covered hands on the wheel"
            true, "l’atelier baigné par la lumière de la verrière", "the studio bathed in light from the skylight"
            false, "portrait de profil, en noir et blanc", "profile portrait, in black and white" ] }
      { Category = "portrait"
        TitleFr = "Lumière de scène"
        TitleEn = "Stage light"
        BodyFr = "Un portrait de musicien éclairé comme un concert : une seule source de lumière, beaucoup d’ombre, et l’attente du bon moment entre deux morceaux."
        BodyEn = "A portrait of a musician lit like a concert: a single light source, plenty of shadow, and waiting for the right moment between two songs."
        Location = "Quartier des spectacles"
        Date = DateOnly(2026, 5, 16)
        Featured = true
        Shots =
          [ false, "le musicien, guitare à la main, dans un rai de lumière", "the musician, guitar in hand, in a shaft of light"
            true, "la scène vide avant le concert, un seul projecteur allumé", "the empty stage before the show, a single spotlight on"
            false, "gros plan sur les doigts sur le manche", "close-up of fingers on the fretboard"
            false, "portrait serré, les yeux fermés", "tight portrait, eyes closed" ] } ]

/// Muted flat colours (no real photo is ever downloaded).
let private palette =
    [| [| 207.0; 203.0; 194.0 |]
       [| 169.0; 166.0; 159.0 |]
       [| 159.0; 176.0; 163.0 |]
       [| 200.0; 184.0; 160.0 |]
       [| 142.0; 138.0; 130.0 |]
       [| 94.0; 111.0; 98.0 |] |]

let private label = "PHOTO À VENIR\nPHOTO COMING SOON"

let private importPlaceholder (svc: ImageService) (storyId: int64 option) (w: int) (h: int) (colourIndex: int) (altFr: string) (altEn: string) =
    task {
        let tmp = Path.Combine(Path.GetTempPath(), "chouk-demo-" + Guid.NewGuid().ToString "N" + ".jpg")

        try
            File.WriteAllBytes(tmp, ImageProcessing.placeholderJpeg w h palette[colourIndex % palette.Length] label)

            match! svc.ImportAsync(tmp, storyId, altFr, altEn, "demo-", CancellationToken.None) with
            | Ok id -> return id
            | Error e -> return failwithf "placeholder import failed: %s" e
        finally
            if File.Exists tmp then
                File.Delete tmp
    }

let private provisionalPrices: PriceInput list =
    [ { CategoryCode = "family"
        PriceFromCents = 32500
        DurationMinutes = Some 90
        ImageCount = Some 40
        DeliveryDays = Some 21
        InclusionsFr = "Séance de 90 minutes\nUne quarantaine d’images retouchées\nGalerie en ligne sous 3 semaines\nConseils de tenue et de lieu"
        InclusionsEn = "90-minute session\nAround forty edited images\nOnline gallery within 3 weeks\nOutfit and location advice"
        IsActive = true }
      { CategoryCode = "couple"
        PriceFromCents = 27500
        DurationMinutes = Some 60
        ImageCount = Some 30
        DeliveryDays = Some 14
        InclusionsFr = "Séance de 60 minutes\nUne trentaine d’images retouchées\nGalerie en ligne sous 2 semaines\nConseils de tenue et de lieu"
        InclusionsEn = "60-minute session\nAround thirty edited images\nOnline gallery within 2 weeks\nOutfit and location advice"
        IsActive = true }
      { CategoryCode = "portrait"
        PriceFromCents = 22500
        DurationMinutes = Some 60
        ImageCount = Some 15
        DeliveryDays = Some 14
        InclusionsFr = "Séance de 60 minutes, préparée ensemble\n15 images retouchées\nGalerie en ligne sous 2 semaines\nÉchange créatif avant la séance"
        InclusionsEn = "60-minute session, planned together\n15 edited images\nOnline gallery within 2 weeks\nCreative conversation before the session"
        IsActive = true } ]

let run (db: ConnectionFactory) (svc: ImageService) (log: string -> unit) =
    task {
        let ct = CancellationToken.None
        let! settings = SiteSettings.getAll db ct

        if settings.ContainsKey SiteSettings.demoStoryIds then
            log "Contenu de démonstration déjà présent (utiliser remove-demo pour le retirer)."
        else
            // Provisional prices: only for categories without a price yet.
            let! existing = Prices.listAll db ct

            for p in provisionalPrices do
                if existing |> List.exists (fun r -> r.CategoryCode = p.CategoryCode && r.PriceFromCents.IsNone) then
                    let! _ = Prices.upsert db ct p
                    ()

            let! _ = SiteSettings.set db ct SiteSettings.pricesProvisional "true"
            let ids = Collections.Generic.List<int64>()
            let mutable colour = 0

            // Oldest first, so numbers follow the session dates.
            for s in stories |> List.sortBy (fun s -> s.Date) do
                let input: StoryInput =
                    { CategoryCode = s.Category
                      SlugFr = Slug.fromText s.TitleFr
                      SlugEn = Slug.fromText s.TitleEn
                      TitleFr = s.TitleFr
                      TitleEn = s.TitleEn
                      BodyFr = s.BodyFr
                      BodyEn = s.BodyEn
                      Location = s.Location
                      SessionDate = Some s.Date
                      // Demo only: real stories need the date of the clients' written authorization.
                      ClientConsentOn = Some(DateOnly.FromDateTime DateTime.UtcNow)
                      MetaTitleFr = None
                      MetaTitleEn = None
                      MetaDescriptionFr = None
                      MetaDescriptionEn = None }

                let! storyId = Stories.create db ct input
                ids.Add storyId
                let mutable cover = None

                for (landscape, altFr, altEn) in s.Shots do
                    let w, h = if landscape then 2400, 1600 else 1600, 2000
                    let! imageId = importPlaceholder svc (Some storyId) w h colour altFr altEn
                    colour <- colour + 1
                    if cover.IsNone && not landscape then cover <- Some imageId

                let! _ = Stories.setCover db ct storyId cover
                do! Stories.publish db ct storyId

                if s.Featured then
                    let! _ = Stories.setFeatured db ct storyId true
                    ()

                log (sprintf "Histoire de démonstration créée : %s (%d images)" s.TitleFr s.Shots.Length)

            let slots =
                [ SiteSettings.heroLeft, 1600, 2000, "une famille marche dans un parc en fin de journée", "a family walking in a park at the end of the day"
                  SiteSettings.heroRight, 1600, 2000, "un couple rit dans une ruelle du Plateau", "a couple laughing in a Plateau back alley"
                  SiteSettings.aboutPortrait, 1600, 2000, "portrait du photographe, appareil à la main", "portrait of the photographer, camera in hand"
                  SiteSettings.menuPhoto, 1600, 2000, "", ""
                  SiteSettings.finalBanner, 2400, 1029, "lumière dorée sur le mont Royal", "golden light on Mount Royal" ]

            for (key, w, h, altFr, altEn) in slots do
                if not (settings.ContainsKey key) then
                    let! imageId = importPlaceholder svc None w h colour altFr altEn
                    colour <- colour + 1
                    let! _ = SiteSettings.set db ct key (string imageId)
                    ()

            let! testimonialId =
                Testimonials.create
                    db
                    ct
                    { AuthorName = "Exemple (à supprimer)"
                      CategoryCode = Some "family"
                      QuoteFr = "Exemple de témoignage : remplacez ce texte par les mots d’un client, avec son autorisation écrite et sa date, puis publiez-le."
                      QuoteEn = "Sample testimonial: replace this text with a client’s own words, with their written permission and its date, then publish it."
                      ClientConsentOn = None
                      IsPublished = false
                      SortOrder = 0 }

            let! _ = SiteSettings.set db ct SiteSettings.demoStoryIds (String.Join(",", ids))
            let! _ = SiteSettings.set db ct "demo_testimonial_id" (string testimonialId)
            log "Démonstration prête. Prix marqués « provisoires » dans l’admin (/admin/tarifs)."
    }

/// Removes demo stories, demo images (files included) and the example testimonial,
/// then resets the story counter to the highest remaining number.
let remove (db: ConnectionFactory) (svc: ImageService) (log: string -> unit) =
    task {
        let ct = CancellationToken.None
        let! settings = SiteSettings.getAll db ct

        let storyIds =
            settings
            |> Map.tryFind SiteSettings.demoStoryIds
            |> Option.map (fun v -> v.Split(',', StringSplitOptions.RemoveEmptyEntries) |> Array.map int64 |> List.ofArray)
            |> Option.defaultValue []

        for id in storyIds do
            let! imgs = Images.forStory db ct id

            for i in imgs do
                do! svc.DeleteAsync(i, ct)

            let! _ = Stories.forceDelete db ct id
            ()

        for key in [ SiteSettings.heroLeft; SiteSettings.heroRight; SiteSettings.aboutPortrait; SiteSettings.menuPhoto; SiteSettings.finalBanner ] do
            match SiteSettings.tryInt64 key settings with
            | Some imageId ->
                match! Images.get db ct imageId with
                | Some img when img.StorageKey.StartsWith("img/demo-", StringComparison.Ordinal) ->
                    let! _ = SiteSettings.remove db ct key
                    do! svc.DeleteAsync(img, ct)
                | _ -> ()
            | None -> ()

        match SiteSettings.tryInt64 "demo_testimonial_id" settings with
        | Some tid ->
            let! _ = Testimonials.delete db ct tid
            ()
        | None -> ()

        let! _ = SiteSettings.remove db ct SiteSettings.demoStoryIds
        let! _ = SiteSettings.remove db ct "demo_testimonial_id"
        let! _ = Stories.resetCounterToMax db ct
        log (sprintf "Démonstration retirée (%d histoires). Les prix restent en place : modifiez-les dans /admin/tarifs." storyIds.Length)
    }
