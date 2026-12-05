/// Long editorial texts of the static pages, FR and EN side by side.
/// Chosen over Markdown files + Markdig (architecture §11 left it to the Developer):
/// no extra dependency and a missing translation stays a compile error.
/// French typography (U+202F) is applied by I18n.tr.
module ChoukStudio.Web.Views.Content

open ChoukStudio.Domain
open ChoukStudio.Web.I18n

// ---------------------------------------------------------------- Home

let homeKicker lang = tr lang "Photographe à Montréal" "Photographer in Montréal"

let homeHeadline lang =
    tr lang "Des séances sans poses figées, racontées en une série d’images." "Unposed sessions, told as a series of images."

let homeIntro lang =
    [ tr
          lang
          "Je photographie les familles, les couples et les personnes qui veulent un portrait qui leur ressemble. Une séance dure d’une à deux heures, en fin de journée ou la fin de semaine, dans un parc, une ruelle ou chez vous."
          "I photograph families, couples and people who want a portrait that looks like them. A session lasts one to two hours, in the late afternoon or on a weekend, in a park, a back alley or at your place."
      tr
          lang
          "Vous ne recevez pas trois photos isolées, mais une série cohérente qui raconte ce moment-là, en couleur, avec quelques images en noir et blanc quand le moment s’y prête."
          "You don’t get three isolated pictures but a coherent series that tells the story of that moment, in colour, with a few black and white images when the moment calls for it." ]

let homeStoriesTitle lang = tr lang "Séances récentes" "Recent sessions"
let homeStoriesSubtitle lang = tr lang "Chaque séance porte un numéro" "Every session has a number"
let homeProcessTitle lang = tr lang "Comment ça se passe" "How it works"
let homeProcessSubtitle lang = tr lang "Quatre étapes, de la demande à la galerie" "Four steps, from request to gallery"
let homePricingTitle lang = tr lang "Tarifs" "Pricing"
let homePricingSubtitle lang = tr lang "Un prix de départ par type de séance" "One starting price per session type"
let finalQuestion lang = tr lang "Une séance vous tente ?" "Thinking about a session?"

let homeEmptyStories lang =
    tr
        lang
        "Les premières séances seront publiées ici très bientôt. En attendant, le déroulement et les tarifs sont détaillés plus bas."
        "The first sessions will be published here very soon. In the meantime, the process and pricing are detailed below."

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
                "Une séance famille ressemble à une fin d’après-midi ordinaire, en un peu plus attentive : on se promène, on se chamaille, on se colle. Je photographie ce qui se passe entre vous plutôt qu’une rangée de sourires."
                "A family session feels like an ordinary late afternoon, just a little more attentive: we walk, tease each other, cuddle. I photograph what happens between you rather than a row of smiles."
          Bullets =
            [ tr lang "Pour les familles avec bébé, jeunes enfants ou ados, et les grands-parents qui veulent être de la photo." "For families with a baby, young children or teens, and grandparents who want to be in the picture."
              tr lang "Au parc, au bord de l’eau ou à la maison, selon l’âge des enfants et la saison." "In a park, by the water or at home, depending on the children’s age and the season."
              tr lang "Une série d’une quarantaine d’images retouchées, en couleur avec quelques noir et blanc." "A series of around forty edited images, in colour with a few in black and white." ]
          MetaDescription =
            tr
                lang
                "Séances photo famille à Montréal : naturelles, sans poses figées, au parc ou à la maison. Soirs et fins de semaine, réponse sous 48 h."
                "Family photo sessions in Montréal: natural, unposed, in a park or at home. Evenings and weekends, reply within 48 hours." }
    | Couple ->
        { Lead =
            tr
                lang
                "Pour un anniversaire, des fiançailles ou simplement parce que vous n’avez aucune photo de vous deux qui vous plaît. On choisit ensemble un lieu qui vous ressemble, et je vous donne des choses à faire plutôt que des poses à tenir."
                "For an anniversary, an engagement, or simply because you don’t have a single photo of the two of you that you like. We pick a place that suits you together, and I give you things to do rather than poses to hold."
          Bullets =
            [ tr lang "Pour les couples qui se disent mal à l’aise devant l’objectif : c’est la majorité, et ça passe vite." "For couples who say they feel awkward in front of a camera: most do, and it passes quickly."
              tr lang "Une ruelle du Plateau, le canal de Lachine, le mont Royal ou votre appartement." "A Plateau back alley, the Lachine Canal, Mount Royal or your apartment."
              tr lang "Des conseils de tenue et de lieu envoyés avant la séance." "Advice on outfits and location sent before the session." ]
          MetaDescription =
            tr
                lang
                "Séances photo couple et fiançailles à Montréal, naturelles et guidées sans poses figées. Conseils de tenue et de lieu inclus."
                "Couple and engagement photo sessions in Montréal, natural and guided without stiff poses. Outfit and location advice included." }
    | ArtisticPortrait ->
        { Lead =
            tr
                lang
                "Un portrait pour vous : un projet personnel, une image pour votre pratique artistique ou un cadeau à vous-même. On prépare la séance ensemble, références, lumière et lieu, pour que l’image ait une intention."
                "A portrait for you: a personal project, an image for your artistic practice or a gift to yourself. We prepare the session together, references, light and location, so the image has an intention."
          Bullets =
            [ tr lang "Pour les artistes, les créatrices et créateurs, et toute personne qui veut un portrait qui a du caractère." "For artists, makers and anyone who wants a portrait with character."
              tr lang "Lumière naturelle ou éclairage d’ambiance, hérité de mes années à photographier des concerts." "Natural light or moody lighting, inherited from my years photographing concerts."
              tr lang "Un échange avant la séance pour définir l’intention et préparer les références." "A conversation before the session to define the intention and gather references." ]
          MetaDescription =
            tr
                lang
                "Portrait artistique à Montréal : une séance préparée ensemble, lumière naturelle ou d’ambiance, pour un portrait qui a du caractère."
                "Artistic portrait sessions in Montréal: prepared together, natural or moody light, for a portrait with character." }

let sessionsIntro lang =
    tr
        lang
        "Chaque séance est présentée comme une histoire : un lieu, quelques lignes et la série d’images telle que les clients l’ont reçue. Les numéros suivent l’ordre de publication."
        "Each session is presented as a story: a place, a few lines and the series of images as the clients received it. Numbers follow the order of publication."

let sessionsEmpty lang =
    tr
        lang
        "Aucune séance n’est encore publiée dans cette catégorie. Les premières arrivent bientôt ; vous pouvez déjà faire une demande."
        "No session has been published in this category yet. The first ones are coming soon; you can already send a request."

// ---------------------------------------------------------------- Experience

let experienceLead lang =
    tr
        lang
        "Une séance se prépare un peu, mais jamais au point de devenir une corvée. Voici ce qui se passe entre votre demande et le moment où vous ouvrez votre galerie."
        "A session needs a little preparation, never so much that it becomes a chore. Here is what happens between your request and the moment you open your gallery."

let experienceSteps lang =
    [ "001.",
      tr lang "La demande" "The request",
      [ tr
            lang
            "Le formulaire prend trois minutes : type de séance, période souhaitée, nombre de personnes et ce qui compte pour vous. Je réponds sous 48 h, en général le soir, en français ou en anglais."
            "The form takes three minutes: session type, preferred period, number of people and what matters to you. I reply within 48 hours, usually in the evening, in French or English." ]
      "002.",
      tr lang "L’échange" "The conversation",
      [ tr
            lang
            "Par courriel ou au téléphone, on choisit la date, le lieu et l’heure. Je privilégie la fin de journée, quand la lumière est douce. La date est réservée une fois confirmée par écrit."
            "By e-mail or phone, we choose the date, place and time. I favour the end of the day, when the light is soft. The date is held once confirmed in writing." ]
      "003.",
      tr lang "La préparation" "Getting ready",
      [ tr
            lang
            "Je vous envoie quelques conseils simples : des tenues dans des tons qui s’accordent sans être identiques, éviter les gros logos, prévoir une collation pour les enfants. Pour un portrait artistique, on rassemble aussi des images de référence."
            "I send you a few simple tips: outfits in tones that go together without matching, no big logos, a snack for the kids. For an artistic portrait, we also gather reference images." ]
      "004.",
      tr lang "La séance" "The session",
      [ tr
            lang
            "Une à deux heures selon la formule. Je vous donne des choses à faire, marcher, vous raconter une histoire, faire la course, plutôt que des poses à tenir. Si un enfant boude, on fait une pause : ça fait partie de la séance."
            "One to two hours depending on the package. I give you things to do, walking, telling each other a story, racing, rather than poses to hold. If a child sulks, we take a break: it’s part of the session." ]
      "005.",
      tr lang "La livraison" "Delivery",
      [ tr
            lang
            "Je trie et retouche chaque image à la main. Vous recevez un lien vers une galerie privée en ligne, hébergée par un service spécialisé et non sur ce site, d’où vous téléchargez vos photos en haute résolution."
            "I sort and edit every image by hand. You receive a link to a private online gallery, hosted by a specialized service rather than on this site, where you download your photos in high resolution." ] ]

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
        "Un prix de départ par type de séance, pour savoir tout de suite à quoi vous attendre. Le prix final dépend de la durée, du nombre de personnes et du lieu ; il est toujours confirmé par écrit avant la séance."
        "One starting price per session type, so you know right away what to expect. The final price depends on length, number of people and location; it is always confirmed in writing before the session."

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
          "Avant Chouk Studio, j’ai passé des années à photographier des concerts dans des salles sombres de Montréal. Une lumière qui change à chaque seconde, des gens qui ne posent pas, des moments qui ne reviennent pas. On apprend vite à observer, à anticiper et à se faire oublier."
          "Before Chouk Studio, I spent years photographing concerts in dark Montréal venues. Light that changes every second, people who don’t pose, moments that never come back. You quickly learn to observe, to anticipate and to make yourself forgotten."
      tr
          lang
          "C’est cette façon de travailler que j’apporte aux familles, aux couples et aux portraits. Je ne vous demanderai pas de sourire sur commande. Je vais plutôt vous mettre en mouvement, vous faire parler, et attendre le moment où vous oubliez l’appareil."
          "That is the way of working I bring to families, couples and portraits. I won’t ask you to smile on command. Instead, I’ll get you moving, get you talking, and wait for the moment you forget the camera."
      tr
          lang
          "J’ai un emploi de jour, ce qui explique mes disponibilités : les soirs de semaine et les fins de semaine. C’est aussi ce qui me permet de prendre peu de séances et de consacrer à chacune le temps de tri et de retouche qu’elle mérite."
          "I have a day job, which explains my availability: weekday evenings and weekends. It also lets me take on few sessions and give each one the sorting and editing time it deserves."
      tr
          lang
          "Je travaille en français et en anglais, partout dans le Grand Montréal."
          "I work in French and English, everywhere in Greater Montréal." ]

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
                "Oui, pour un usage personnel : impression, albums, réseaux sociaux. Une mention de Chouk Studio est appréciée, sans être obligatoire. Les droits d’auteur restent au photographe ; un usage commercial se discute à part."
                "Yes, for personal use: prints, albums, social media. A credit to Chouk Studio is appreciated but not required. Copyright stays with the photographer; commercial use is discussed separately." ] }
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
