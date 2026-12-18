/// Long editorial texts of the static pages, FR and EN side by side.
/// Chosen over Markdown files + Markdig (architecture §11 left it to the Developer):
/// no extra dependency and a missing translation stays a compile error.
/// French typography (U+202F) is applied by I18n.tr.
module ChoukStudio.Web.Views.Content

open ChoukStudio.Domain
open ChoukStudio.Web.I18n

// ---------------------------------------------------------------- Home

let homeKicker lang = tr lang "Photographe à Montréal" "Photographer in Montréal"

let homeHeadline lang = tr lang "Des images vraies, sans poses figées." "True images, no stiff poses."

let homeIntro lang =
    tr
        lang
        "Familles, couples et portraits, en fin de journée ou la fin de semaine."
        "Families, couples and portraits, in the late afternoon or on weekends."

let homeStoriesTitle lang = tr lang "Séances récentes" "Recent sessions"
let homeStoriesSubtitle lang = tr lang "Une séance, une histoire" "One session, one story"
let homeProcessTitle lang = tr lang "Comment ça se passe" "How it works"
let homeProcessSubtitle lang = tr lang "Quatre étapes simples" "Four simple steps"
let homePricingTitle lang = tr lang "Tarifs" "Pricing"
let homePricingSubtitle lang = tr lang "Prix de départ" "Starting prices"
let finalQuestion lang = tr lang "Une séance vous tente ?" "Thinking about a session?"

let homeEmptyStories lang =
    tr lang "Les premières séances arrivent bientôt." "The first sessions are coming soon."

// ---------------------------------------------------------------- Categories

type CategoryText =
    { Lead: string
      Bullets: string list
      MetaDescription: string }

let category lang c =
    match c with
    | Family ->
        { Lead =
            tr
                lang
                "Ce qui se passe entre vous, plutôt qu’une rangée de sourires."
                "What happens between you, rather than a row of smiles."
          Bullets =
            [ tr lang "Bébés, enfants, ados et grands-parents." "Babies, kids, teens and grandparents."
              tr lang "Au parc, au bord de l’eau ou à la maison." "In a park, by the water or at home."
              tr lang "Une quarantaine d’images retouchées." "Around forty edited images." ]
          MetaDescription =
            tr
                lang
                "Séances photo famille à Montréal : naturelles, sans poses figées, au parc ou à la maison. Soirs et fins de semaine, réponse sous 48 h."
                "Family photo sessions in Montréal: natural, unposed, in a park or at home. Evenings and weekends, reply within 48 hours." }
    | Couple ->
        { Lead =
            tr
                lang
                "Anniversaire, fiançailles, ou juste une belle photo de vous deux."
                "An anniversary, an engagement, or just a good photo of the two of you."
          Bullets =
            [ tr lang "Mal à l’aise devant l’objectif ? Ça passe vite." "Awkward in front of a camera? It passes quickly."
              tr lang "Le Plateau, le canal de Lachine, le mont Royal ou chez vous." "The Plateau, the Lachine Canal, Mount Royal or your place."
              tr lang "Conseils de tenue et de lieu inclus." "Outfit and location advice included." ]
          MetaDescription =
            tr
                lang
                "Séances photo couple et fiançailles à Montréal, naturelles et guidées sans poses figées. Conseils de tenue et de lieu inclus."
                "Couple and engagement photo sessions in Montréal, natural and guided without stiff poses. Outfit and location advice included." }
    | ArtisticPortrait ->
        { Lead =
            tr
                lang
                "Un portrait qui a du caractère, préparé ensemble."
                "A portrait with character, prepared together."
          Bullets =
            [ tr lang "Pour les artistes, créatrices et créateurs." "For artists and makers."
              tr lang "Lumière naturelle ou d’ambiance." "Natural or moody light."
              tr lang "Références et intention définies avant la séance." "References and intention set before the session." ]
          MetaDescription =
            tr
                lang
                "Portrait artistique à Montréal : une séance préparée ensemble, lumière naturelle ou d’ambiance, pour un portrait qui a du caractère."
                "Artistic portrait sessions in Montréal: prepared together, natural or moody light, for a portrait with character." }

let sessionsIntro lang =
    tr
        lang
        "Chaque séance, racontée en images."
        "Every session, told in pictures."

let sessionsEmpty lang =
    tr lang "Les premières séances arrivent bientôt." "The first sessions are coming soon."

// ---------------------------------------------------------------- Experience

let experienceLead lang =
    tr
        lang
        "De votre demande à votre galerie, en cinq étapes."
        "From your request to your gallery, in five steps."

let experienceSteps lang =
    [ "001.",
      tr lang "La demande" "The request",
      [ tr lang "Un formulaire de trois minutes. Je réponds sous 48 h." "A three-minute form. I reply within 48 hours." ]
      "002.",
      tr lang "L’échange" "The conversation",
      [ tr lang "On choisit la date, le lieu et l’heure de la belle lumière." "We pick the date, the place and the time of the best light." ]
      "003.",
      tr lang "La préparation" "Getting ready",
      [ tr lang "Quelques conseils simples pour les tenues." "A few simple tips on outfits." ]
      "004.",
      tr lang "La séance" "The session",
      [ tr lang "Une à deux heures. On bouge, on joue, on se parle." "One to two hours. We move, play and talk." ]
      "005.",
      tr lang "La livraison" "Delivery",
      [ tr lang "Vos photos retouchées dans une galerie privée en ligne." "Your edited photos in a private online gallery." ] ]

let experienceReceiveTitle lang = tr lang "Ce que vous recevez" "What you receive"

let experienceReceive lang =
    [ tr lang "Une série d’images retouchées, en haute résolution, prêtes à imprimer." "A series of edited, high-resolution images, ready to print."
      tr lang "Une version adaptée au partage en ligne." "A version suited to sharing online."
      tr lang "Une galerie privée accessible pendant au moins trois mois." "A private gallery available for at least three months."
      tr lang "Le droit d’imprimer et de partager vos photos pour un usage personnel." "The right to print and share your photos for personal use." ]

// ---------------------------------------------------------------- Pricing

let pricingLead lang =
    tr
        lang
        "Le prix final est confirmé par écrit avant la séance."
        "The final price is confirmed in writing before the session."

let pricingExtrasTitle lang = tr lang "Bon à savoir" "Good to know"

let pricingExtras lang =
    [ tr lang "Aucun paiement ne se fait sur ce site. Un dépôt peut être demandé pour réserver la date ; les modalités figurent dans la confirmation écrite." "No payment is made on this site. A deposit may be requested to hold the date; terms are given in the written confirmation."
      tr lang "Les séances ont lieu les soirs de semaine et les fins de semaine." "Sessions take place on weekday evenings and on weekends."
      tr lang "Cartes-cadeaux et mini-séances saisonnières : pas encore offertes." "Gift cards and seasonal mini-sessions: not offered yet." ]

// ---------------------------------------------------------------- About

let aboutTitle lang = tr lang "Derrière l’objectif" "Behind the camera"

let aboutParagraphs lang =
    [ tr
          lang
          "J’ai appris la photo dans les salles de concert de Montréal : observer, anticiper, se faire oublier."
          "I learned photography in Montréal concert venues: observe, anticipate, go unnoticed."
      tr
          lang
          "Pas de sourire sur commande : on bouge, on parle, et j’attends le moment où vous oubliez l’appareil."
          "No smiling on command: we move, we talk, and I wait for the moment you forget the camera."
      tr
          lang
          "Soirs et fins de semaine, en français ou en anglais, partout dans le Grand Montréal."
          "Evenings and weekends, in French or English, all over Greater Montréal." ]

let aboutValuesTitle lang = tr lang "Ce à quoi je tiens" "What I care about"

let aboutValues lang =
    [ tr lang "La lumière naturelle, et l’heure qui la rend belle." "Natural light, and the time of day that makes it beautiful."
      tr lang "Des images vraies plutôt que parfaites." "True images rather than perfect ones."
      tr lang "Le consentement : aucune photo n’est publiée sans votre autorisation écrite, encore moins celles de vos enfants." "Consent: no photo is published without your written permission, least of all photos of your children." ]

// ---------------------------------------------------------------- FAQ

type FaqItem =
    { Id: string
      Question: string
      Answer: string list }

let faq lang =
    [ { Id = "q-tenues"
        Question = tr lang "Quoi porter pour la séance ?" "What should we wear?"
        Answer =
          [ tr
                lang
                "Des vêtements dans lesquels vous êtes à l’aise, dans deux ou trois tons qui s’accordent sans être identiques. Évitez les gros logos et les motifs très fins, qui attirent l’œil. Je vous envoie un petit guide après la confirmation."
                "Clothes you feel comfortable in, in two or three tones that go together without matching. Avoid big logos and very fine patterns, which draw the eye. I send you a short guide after confirmation." ] }
      { Id = "q-meteo"
        Question = tr lang "Et s’il pleut ?" "What if it rains?"
        Answer =
          [ tr
                lang
                "On surveille la météo ensemble la veille. S’il pleut vraiment, on reporte sans frais ou on déplace la séance à l’intérieur, chez vous par exemple. Un ciel gris, lui, donne souvent une très belle lumière."
                "We watch the forecast together the day before. If it really rains, we reschedule at no charge or move the session indoors, at your place for instance. An overcast sky often gives beautiful light." ] }
      { Id = "q-enfants"
        Question = tr lang "Mes enfants ne tiennent pas en place. Est-ce un problème ?" "My kids can’t sit still. Is that a problem?"
        Answer =
          [ tr
                lang
                "Non, c’est même souhaitable. La séance est construite autour de jeux et de déplacements, pas de poses. Si un enfant a besoin d’une pause ou d’une collation, on s’arrête : ces moments donnent souvent les images les plus vraies."
                "No, it’s actually welcome. The session is built around games and moving around, not poses. If a child needs a break or a snack, we stop: those moments often give the truest images." ] }
      { Id = "q-delai"
        Question = tr lang "Combien de temps avant de recevoir les photos ?" "How long until we get the photos?"
        Answer =
          [ tr
                lang
                "Le délai est indiqué pour chaque formule sur la page Tarifs, en général deux à trois semaines. Je vous préviens si une période chargée l’allonge."
                "The turnaround is given for each package on the Pricing page, usually two to three weeks. I let you know if a busy period makes it longer." ] }
      { Id = "q-livraison"
        Question = tr lang "Comment les photos sont-elles livrées ?" "How are the photos delivered?"
        Answer =
          [ tr
                lang
                "Par une galerie privée en ligne, protégée par un lien personnel, chez un service spécialisé dans la livraison de photos. Vous y téléchargez toutes vos images en haute résolution."
                "Through a private online gallery, protected by a personal link, on a service specialized in photo delivery. You download all your images there in high resolution." ] }
      { Id = "q-droits"
        Question = tr lang "Puis-je imprimer et partager mes photos ?" "Can I print and share my photos?"
        Answer =
          [ tr
                lang
                "Oui, pour un usage personnel : impression, albums, réseaux sociaux. Une mention d’Au Clair des Nôtres est appréciée, sans être obligatoire. Les droits d’auteur restent au photographe ; un usage commercial se discute à part."
                "Yes, for personal use: prints, albums, social media. A credit to Au Clair des Nôtres is appreciated but not required. Copyright stays with the photographer; commercial use is discussed separately." ] }
      { Id = "q-publication"
        Question = tr lang "Publiez-vous les photos de vos clients ?" "Do you publish your clients’ photos?"
        Answer =
          [ tr
                lang
                "Seulement avec votre autorisation écrite, que vous pouvez refuser sans que ça change quoi que ce soit à votre séance. Pour les enfants, l’accord des parents est toujours demandé et aucun prénom n’est publié."
                "Only with your written permission, which you can decline without it changing anything about your session. For children, parental consent is always requested and no first name is published." ] }
      { Id = "q-lieux"
        Question = tr lang "Où ont lieu les séances ?" "Where do sessions take place?"
        Answer =
          [ tr
                lang
                "Partout dans le Grand Montréal : parcs, bords de l’eau, ruelles, ou chez vous. Je vous propose des lieux selon la saison et l’heure. Au-delà du Grand Montréal, des frais de déplacement s’ajoutent ; ils sont annoncés avant la confirmation."
                "Anywhere in Greater Montréal: parks, waterfronts, back alleys, or your home. I suggest places depending on the season and time of day. Beyond Greater Montréal, a travel fee applies; it is quoted before confirmation." ] }
      { Id = "q-disponibilites"
        Question = tr lang "Quand êtes-vous disponible ?" "When are you available?"
        Answer =
          [ tr
                lang
                "Les soirs de semaine, surtout de mai à septembre quand la lumière dure, et les fins de semaine toute l’année."
                "On weekday evenings, especially from May to September when the light lasts, and on weekends all year round." ] }
      { Id = "q-depot"
        Question = tr lang "Faut-il verser un dépôt ?" "Is a deposit required?"
        Answer =
          [ tr
                lang
                "Un dépôt peut être demandé pour réserver la date. Les modalités sont précisées dans la confirmation écrite. Aucun paiement ne se fait sur ce site."
                "A deposit may be requested to hold the date. The terms are set out in the written confirmation. No payment is made on this site." ] }
      { Id = "q-report"
        Question = tr lang "Peut-on annuler ou reporter ?" "Can we cancel or reschedule?"
        Answer =
          [ tr
                lang
                "Oui. Prévenez-moi dès que possible : un report pour cause de météo ou de maladie se fait sans frais. Les conditions d’annulation sont indiquées dans la confirmation écrite."
                "Yes. Let me know as early as possible: rescheduling because of weather or illness is free. Cancellation terms are given in the written confirmation." ] }
      { Id = "q-langue"
        Question = tr lang "La séance peut-elle se dérouler en anglais ?" "Can the session be in English?"
        Answer =
          [ tr
                lang
                "Oui, en français ou en anglais, ou un mélange des deux : c’est souvent le cas dans les familles montréalaises."
                "Yes, in French or English, or a mix of both: that is often the case in Montréal families." ] } ]

// ---------------------------------------------------------------- Booking

let bookingTitle lang = tr lang "Demande de séance" "Session request"

let bookingLead lang =
    tr
        lang
        "Parlez-moi de votre projet. Ce formulaire n’est pas une réservation : je vous réponds sous 48 h pour en discuter, et la date est confirmée ensemble par écrit."
        "Tell me about your project. This form is not a booking: I reply within 48 hours to talk it over, and the date is confirmed together in writing."

let thanksTitle lang = tr lang "Merci, votre demande est bien partie." "Thank you, your request is on its way."

let thanksBody lang =
    [ tr
          lang
          "Je vous réponds sous 48 h, en général en soirée. Un courriel de confirmation vient de vous être envoyé avec le récapitulatif de vos choix ; pensez à vérifier vos courriels indésirables."
          "I will reply within 48 hours, usually in the evening. A confirmation e-mail with a summary of your choices has just been sent to you; please check your spam folder."
      tr lang "Rien n’est réservé tant que la date n’est pas confirmée par écrit." "Nothing is booked until the date is confirmed in writing." ]

// ---------------------------------------------------------------- 404

let notFoundTitle lang = tr lang "Cette page n’existe pas (ou plus)." "This page doesn’t exist (anymore)."

let notFoundBody lang =
    tr
        lang
        "Le lien est peut-être ancien, ou l’adresse contient une faute de frappe. Les séances, les tarifs et le formulaire de demande restent à portée de clic."
        "The link may be old, or the address may contain a typo. Sessions, pricing and the request form are just a click away."
