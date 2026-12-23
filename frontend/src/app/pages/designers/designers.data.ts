import { Product } from '../../models/product.model';

/** A Journal post relevant to a designer — used for two-way internal linking. */
export interface RelatedPost {
  /** Blog post slug (the DB-driven post served at /blog/:slug). */
  slug: string;
  /** Exact published title, shown as the link text. */
  title: string;
}

export interface DesignerProfile {
  slug: string;
  name: string;
  metaTitle: string;
  metaDescription: string;
  /** Country of origin, era active — short phrase shown under H1. */
  origin: string;
  /** Lead paragraph (300-400 chars). */
  intro: string;
  /** A few short paragraphs covering history + signature look. */
  history: string[];
  /** Bulleted authenticity / identification tips. */
  identification: string[];
  /**
   * Optional override for the identification section heading. Defaults to
   * "How to identify authentic {name}". Category C brands (well-surviving but
   * thinly documented, with no real counterfeit market) use a "How to recognise
   * vintage {name}" framing instead — recognition, not authentication.
   */
  identificationHeading?: string;
  /**
   * Patterns to match against a product Name (lowercased) — if ANY match, the
   * product belongs to this designer. Use the most distinctive substring for
   * each, ordered specific-first.
   */
  productMatchers: string[];
  /**
   * Journal posts to cross-link from this designer hub (and which link back to
   * it). Builds a topic cluster so the hub and the post reinforce each other in
   * search rather than competing. Keep titles in sync with the published post.
   * Drafts may be listed: the page only shows posts that are published.
   */
  relatedPosts?: RelatedPost[];
}

// Shared post references so the slug/title stay consistent across designers.
const ST_MICHAEL_POST: RelatedPost = {
  slug: 'st-michael-by-ms-how-to-identify-and-date-vintage-marks-spencer-clothing',
  title: 'St Michael by M&S: How to Identify & Date Vintage Clothing',
};
const RAYON_POST: RelatedPost = {
  slug: 'the-rise-and-fall-of-rayon',
  title: 'The Rise and Fall of Rayon',
};
const LESLIE_FAY_POST: RelatedPost = {
  slug: 'how-to-identify-and-date-vintage-leslie-fay-dresses',
  title: 'How to Identify and Date Vintage Leslie Fay Dresses',
};
const CAROLINE_WELLS_POST: RelatedPost = {
  slug: 'how-to-identify-vintage-caroline-wells-collection-dresses',
  title: 'How to Identify Vintage Caroline Wells Collection Dresses',
};
const CAROLE_LITTLE_POST: RelatedPost = {
  slug: 'how-to-identify-and-date-vintage-carole-little-dresses',
  title: 'How to Identify and Date Vintage Carole Little Dresses',
};
const ROBBIE_BEE_POST: RelatedPost = {
  slug: 'how-to-identify-vintage-robbie-bee-dresses',
  title: 'How to Identify Vintage Robbie Bee Dresses',
};
const VIYELLA_POST: RelatedPost = {
  slug: 'how-to-identify-and-date-vintage-viyella',
  title: 'How to Identify and Date Vintage Viyella',
};
const LAURA_ASHLEY_POST: RelatedPost = {
  slug: 'how-to-identify-and-date-vintage-laura-ashley-dresses',
  title: 'How to Identify and Date Vintage Laura Ashley Dresses',
};
const US_LABELS_COMPARISON_POST: RelatedPost = {
  slug: 'how-to-tell-vintage-american-dress-labels-apart',
  title: 'Telling Vintage American Dress Labels Apart: Leslie Fay, Liz Claiborne, Alfred Dunner & Sag Harbor',
};

export const DESIGNERS: DesignerProfile[] = [
  {
    slug: 'leslie-fay',
    name: 'Leslie Fay',
    metaTitle: 'Vintage Leslie Fay Dresses — 1980s & 1990s American',
    metaDescription: 'Vintage Leslie Fay dresses — the moderately priced American department-store label of the 1980s and 90s. Structured day and occasion dresses, hand-picked and inspected.',
    origin: 'New York, USA — founded 1947',
    intro: 'Leslie Fay was one of America\'s big mid-market dress houses — a mass-market maker of moderately priced, stylishly conservative womenswear rather than a high-fashion design label. Its day and occasion dresses filled 1980s and 90s department stores, and original pieces are collected today for their era-typical cut and department-store construction rather than for any single signature look.',
    history: [
      'Leslie Fay was a US women\'s apparel manufacturer founded in 1947 by Fred Pomerantz and named after his daughter. It produced moderately priced women\'s clothing — mainly dresses and sportswear, alongside careerwear and occasionwear — sold through department and specialty stores across the United States. It functioned primarily as a mass-market supplier, not a high-fashion design house, and was widely described as producing "stylishly conservative" womenswear for the middle market.',
      'Its strongest commercial period was the 1980s to the early 1990s. At its peak around 1990 revenues reached roughly $859 million, making it a major player in US department-store womenswear, and it expanded its branding through multiple labels and licensing deals during this period.',
      'In 1993 the company disclosed major accounting irregularities and filed for Chapter 11 shortly after, bringing store-order reductions, plant closures and layoffs. It later restructured and continued in reduced form through the late 1990s and early 2000s. For collectors this makes the peak-era pieces, broadly pre-mid-1990s, the ones most associated with the label.',
    ],
    identificationHeading: 'How to recognise vintage Leslie Fay',
    identification: [
      'Start with the woven "Leslie Fay" label. Its design changed across the decades and the company\'s many sub-labels, so it confirms the brand but no single version pins a piece to an exact year on its own.',
      'Expect era-typical fabrics, not a signature cloth. Peak-era Leslie Fay used polyester and other synthetic blends common for the period — so fabric helps place the era but does not authenticate the brand, and no one fibre is a mark of a "genuine" piece.',
      'Read the construction and prints as era context. Mass-produced, structured, office-appropriate tailoring to department-store standards, and seasonal prints — florals, geometrics and novelty patterns — are typical of the period, but they are shared across many department-store brands, so they date a piece rather than prove the label.',
      'Recognise it by triangulation, not a signature. Because Leslie Fay was a mass-market house, no single print or silhouette — not polka dots, not peplums — is brand-defining; read the label, the construction and the overall 1980s–90s department-store styling together rather than relying on any one "tell".',
    ],
    productMatchers: ['leslie fay'],
    relatedPosts: [LESLIE_FAY_POST, US_LABELS_COMPARISON_POST, RAYON_POST],
  },
  {
    slug: 'carole-little',
    name: 'Carole Little',
    metaTitle: 'Vintage Carole Little Dresses — 1980s & 1990s Rayon Florals',
    metaDescription: 'Vintage Carole Little — the Los Angeles label known for rayon florals, soft draped silhouettes and bold, painterly prints. One-of-a-kind pieces, hand-inspected, UK shipping.',
    origin: 'Los Angeles, USA — founded mid-1970s',
    intro: 'Carole Little\'s Los Angeles label became closely associated with soft, draped rayon dresses in bold floral and painterly abstract prints — an accessible, California-meets-bohemian take on contemporary womenswear.',
    history: [
      'Carole Little founded the Los Angeles label in the mid-1970s with her business partner Leonard Rabinowitz, and through the 1980s and 90s it grew into a well-known American contemporary womenswear brand — associated with relaxed silhouettes, bold prints, and saturated colours, sold largely through US department stores.',
      'The label is best known for soft, draped dresses and separates — flowing rayon midi and maxi styles in bold florals and painterly abstract prints. On the resale market today they are valued mainly for their prints and drape rather than for a famous name or high monetary value.',
      'The original Carole Little company ran into financial trouble in the early 2000s; its trademarks were acquired out of bankruptcy by Cherokee Inc. in 2002 and have been licensed to other retailers since, so no continuous original design house survives. Original-era pieces from the 1980s and 90s are the collectable vintage ones — but because the name later continued under licence, not every garment labelled "Carole Little" is old.',
    ],
    identificationHeading: 'How to recognise vintage Carole Little',
    identification: [
      'Look for a woven or printed "Carole Little" label. Some pieces also carry the "Saint-Tropez West" sub-label — an early Carole Little line — so its presence tends to point to an earlier piece, though treat it as a soft hint rather than a precise date.',
      'Rayon appears frequently, but so do blends — rayon/silk, rayon/polyester and other lightweight draping fabrics. Read the fibre content as era-typical context rather than an authenticity test; not every genuine piece is rayon.',
      'Silhouettes tend to be relaxed and flowing — bias-cut or draped shaping, midi and maxi lengths, sometimes with a waist tie or soft shaping seams. These are recurring tendencies, not guaranteed features.',
      'Prints are often large-scale florals or painterly, brushstroke-style abstracts in high-contrast, saturated colours — small ditsy or sharply geometric patterns are less common, though not absent.',
    ],
    productMatchers: ['carole little'],
    relatedPosts: [CAROLE_LITTLE_POST, RAYON_POST],
  },
  {
    slug: 'caroline-wells',
    name: 'Caroline Wells',
    metaTitle: 'Caroline Wells Collection — Vintage 90s Dresses',
    metaDescription: 'Vintage Caroline Wells Collection — a little-documented American label found mostly on 1990s floral dresses and separates. Each a one-of-a-kind piece, hand-inspected.',
    origin: 'USA — late 20th century, mostly 1990s',
    intro: 'Caroline Wells Collection is a little-documented American womenswear label most commonly found on 1990s dresses and separates. Because company records are scarce, identification relies largely on surviving garments rather than published brand histories.',
    history: [
      'Caroline Wells Collection is most commonly encountered on garments dating from the 1990s. With so little published company history, the brand is best understood through the surviving pieces themselves rather than corporate records.',
      'Examples found on the vintage market are mainly dresses and separates — floral day dresses, rayon and rayon-blend pieces, coordinated separates and skirt sets. Most appear to have been made for the American department-store market and reflect mainstream women\'s fashion of the period.',
      'Because there is no documented label chronology, dating and identification rely primarily on the garment label, the fabric content, and the construction details.',
    ],
    identificationHeading: 'How to recognise vintage Caroline Wells',
    identification: [
      'Look for a label reading "Caroline Wells Collection" — a woven or printed brand tag typical of late-twentieth-century American apparel. The full wording, with "Collection", is the clearest identifier and helps distinguish it from similarly named labels.',
      'Rayon and rayon blends appear frequently among surviving dresses, alongside other lightweight woven dress fabrics — but fabric is not an authenticity test, and not every genuine piece is 100% rayon.',
      'Many examples carry floral or botanical prints in medium- to large-scale all-over patterns — a recurring characteristic rather than a way to identify the brand on its own.',
      'Common features include midi and maxi lengths, relaxed fits, button-front styles, and scoop, square or softly shaped necklines — recurring design traits rather than definitive identifiers.',
    ],
    productMatchers: ['caroline wells'],
    relatedPosts: [CAROLINE_WELLS_POST, RAYON_POST],
  },
  {
    slug: 'laura-ashley',
    name: 'Laura Ashley',
    metaTitle: 'Vintage Laura Ashley Dresses — Authentic 1970s & 80s Prairie',
    metaDescription: 'Authentic vintage Laura Ashley prairie and floral dresses from the 1970s and 80s. The original cottagecore brand — hand-picked, UK shipping.',
    origin: 'Wales, UK — founded 1953',
    intro: 'Laura Ashley\'s prairie dresses essentially invented the cottagecore aesthetic decades before the term existed. Authentic 1970s and 80s pieces — with their woven labels, smocked bodices, and signature floral prints — are now among the most consistently collected British vintage labels.',
    history: [
      'Laura and Bernard Ashley founded the company in Wales in 1953, initially printing fabric. By the mid-1960s the brand had moved into ready-to-wear, and by the 1970s the Laura Ashley prairie dress was a defining piece of British fashion.',
      'The peak collector era is roughly 1975-1989: high-necked, smock-bodice, full-skirted dresses in small-scale floral cotton prints, often with white piping, lace trim, or pin-tucks. The brand pioneered what we now call cottagecore.',
      'The original company entered administration in 2020. Today the Laura Ashley name has been licensed to various retailers, but the original UK-manufactured pieces from the 1970s and 80s remain distinct in quality and construction.',
    ],
    identification: [
      'Genuine 1970s/80s labels are woven (not printed) and read "Laura Ashley" in a slim serif, with "Made in Wales", "Made in Great Britain", or "Made in Carno" on a second line.',
      'Original-era prints are small-scale florals on lightweight cotton or cotton-poly — never large abstract patterns or polyester.',
      'Construction details: smocked bodices, pin-tucks, lace or eyelet trim, covered buttons, and either a tie back or a high-neck collar.',
      'Be wary of post-2010 reissues which use heavier modern cotton and printed (not woven) labels.',
    ],
    productMatchers: ['laura ashley'],
    relatedPosts: [LAURA_ASHLEY_POST],
  },
  {
    slug: 'rockmount-ranch-wear',
    name: 'Rockmount Ranch Wear',
    metaTitle: 'Vintage Rockmount Ranch Wear — Authentic Western Shirts',
    metaDescription: 'Authentic vintage Rockmount Ranch Wear western shirts. The Denver-original sawtooth-pocket label — hand-picked, UK shipping.',
    origin: 'Denver, Colorado — founded 1946',
    intro: 'Rockmount Ranch Wear is widely credited with popularising the snap-front western shirt and helping establish many of the design features associated with modern westernwear. Founded in Denver in 1946, the brand keeps many of its signature sawtooth-pocket, snap-front features in production today, and its classic shirts align closely with contemporary western-inspired fashion.',
    history: [
      '"Papa" Jack A. Weil founded Rockmount Ranch Wear in Denver, Colorado in 1946. He is widely credited with popularising the snap-front western shirt and helping establish many of the design features — including the sawtooth chest pocket — now associated with modern westernwear.',
      'The brand is still family-owned and operated from the same downtown Denver building. Genuine vintage pieces — particularly from the 1980s and 90s — are recognised by their distinctive label evolution and increasingly vivid embroidery work.',
      'Rockmount\'s electric-coloured solid shirts, "Diamond Pioneer" snap details, and overstated yokes align closely with the contemporary western-inspired fashion trends that have brought renewed visibility to vintage westernwear in recent years.',
    ],
    identification: [
      'Look for Rockmount Ranch Wear labels referencing Denver, Colorado and the company\'s westernwear heritage — wording varies by decade and is itself useful for dating.',
      'Authentic pieces feature pearl-snap (or pearl-imitation snap) closures, sawtooth chest pockets, and either embroidery or a contrast yoke.',
      'Fabric is typically cotton, cotton-blend, or — on dressier pieces — rayon. Polyester-blend Rockmounts also exist.',
      'Many vintage examples carry "Made in USA" labels.',
    ],
    productMatchers: ['rockmount'],
  },
  {
    slug: 'st-michael',
    name: 'St Michael (Marks & Spencer)',
    metaTitle: 'Vintage St Michael (M&S) Clothing — Dresses & Knitwear',
    metaDescription: 'Shop vintage St Michael — Marks & Spencer\'s original house label of the 1970s-90s: dresses, knitwear and blouses, hand-picked and inspected. Plus how to identify and date the M&S label.',
    origin: 'United Kingdom — Marks & Spencer house label, 1928–2000',
    intro: 'St Michael was Marks & Spencer\'s house label for the better part of the 20th century, and authentic vintage St Michael clothing is popular with vintage collectors for its construction quality and era-defining prints. The dresses, knitwear, blouses and tailored skirts that filled British wardrobes from the 1970s to the 90s came from a period when M&S was closely tied to British manufacturing and clothes built to last.',
    history: [
      'The St Michael name was introduced by Simon Marks in 1928, in honour of his father and M&S co-founder, Michael Marks. (The name first appeared in 1927 and was registered as a trademark in 1928.) By 1950, virtually all of Marks & Spencer\'s general merchandise carried the St Michael label.',
      'For vintage collectors, the 1970s through the early 1990s account for many of the St Michael garments found on today\'s vintage market: tartan wool skirts, knitted floral cotton tops, smart blouses, and the printed dresses that filled British wardrobes during those decades.',
      'The St Michael label was retired in 2000 in favour of M&S sub-brands, and briefly returned as a limited heritage emblem on clothing in 2021. Original pieces from the historic brand run therefore date from before 2000, and are now vintage by most collectors\' standards.',
    ],
    identification: [
      'Look for the woven "St Michael" label, often with a country of manufacture. Earlier examples are typically marked "Made in England" or "Made in Great Britain"; later pieces may have been made in Portugal, Morocco, Malta, Sri Lanka, or other overseas production centres M&S used.',
      'A second, smaller label inside often gives the M&S size and care instructions, sometimes with a style or product number — useful for cross-referencing.',
      'Label design changed significantly over the decades. Script logos, typography, sizing formats, and fibre-content and care labels can often narrow a garment\'s production date to a particular decade.',
      'Wool, viscose, and cotton feature heavily across the era — check the composition label for the fabric story.',
      'Compared with many modern high-street garments, well-preserved St Michael pieces often display neat finishing, durable stitching and quality fabrics. Construction varies between garment types and decades, so no single sewing detail should be treated as an authenticity test.',
    ],
    productMatchers: ['st michael'],
    relatedPosts: [ST_MICHAEL_POST],
  },
  {
    slug: 'viyella',
    name: 'Viyella',
    metaTitle: 'Vintage Viyella — British Wool & Cotton Heritage',
    metaDescription: 'Authentic vintage Viyella — the British wool-cotton cloth first branded in 1890s Nottingham. Soft tartan shirts, blouses and tailored pieces, hand-picked.',
    origin: 'Nottingham, England — fabric brand registered in the 1890s',
    intro: 'Viyella is one of the oldest names in British cloth: a soft twill of merino wool and cotton, first branded by William Hollins & Co. of Nottingham in the 1890s and often cited as one of the world\'s earliest registered fabric trademarks. Vintage Viyella — tartan shirts, tailored blouses, and checked separates — is valued for a warmth and softness that modern blends rarely match.',
    history: [
      'Viyella was developed by William Hollins & Co. at their mills near Nottingham, and the name was registered as a fabric trademark in the 1890s — frequently described as the first branded fabric of its kind. The signature cloth is a twill blend of merino wool and cotton.',
      'Through the 20th century Viyella became a byword for quality British tailoring and easy warmth — used for shirts, blouses, dresses and childrenswear, and sold both as cloth by the yard and as finished garments under the Viyella name.',
      'Genuine vintage Viyella is valued for its soft handle, its tartans and checks, and a build quality that has kept pieces wearable for decades. As with most heritage British labels, the woven label and the fabric itself are the surest way to recognise it.',
    ],
    identificationHeading: 'How to recognise vintage Viyella',
    identification: [
      'Look for the woven "Viyella" label, often paired with "Made in England" or "Made in Great Britain" on older pieces.',
      'The cloth is a soft, lightly brushed wool-cotton twill — check the composition label for a wool/cotton blend rather than pure cotton or synthetic.',
      'Tartans, tattersall checks, and fine prints are characteristic.',
      'Quality construction: neat seams, substantial buttons, and a soft but substantial drape.',
    ],
    productMatchers: ['viyella'],
    relatedPosts: [VIYELLA_POST],
  },
  {
    slug: 'robbie-bee',
    name: 'Robbie Bee',
    metaTitle: 'Vintage Robbie Bee Dresses — 1980s & 90s American',
    metaDescription: 'Authentic vintage Robbie Bee dresses — the 1980s-90s American label of floral rayon and silky shift styles. Hand-picked, inspected, UK shipping.',
    origin: 'USA — active 1980s-1990s',
    intro: 'Robbie Bee was an American dress label of the 1980s and 90s, producing the floral rayons, silky shifts, and easy department-store silhouettes typical of the period — part of the same cohort as Carole Little, Caroline Wells, and R&K Originals.',
    history: [
      'Robbie Bee was one of the mid-priced American dress labels that filled US department stores through the 1980s and 90s, alongside names like Carole Little, R&K Originals, and Caroline Wells.',
      'Its pieces favour the era\'s wearable silhouettes — florals, shifts, and midi dresses in rayon and silky fabrics — the kind of relaxed, printed dressing associated with the period.',
      'As with most of this cohort, genuine pieces are now firmly vintage, valued for their prints and drape rather than for a single signature design.',
    ],
    identificationHeading: 'How to recognise vintage Robbie Bee',
    identification: [
      'Look for the woven "Robbie Bee" label.',
      'Fabrics are typically rayon or silky synthetics with a fluid drape — recurring era context rather than an authenticity test.',
      'All-over florals and simple shift or midi silhouettes are characteristic of the era.',
    ],
    productMatchers: ['robbie bee'],
    relatedPosts: [ROBBIE_BEE_POST, RAYON_POST],
  },
  {
    slug: 'rk-originals',
    name: 'R&K Originals',
    metaTitle: 'Vintage R&K Originals Dresses — Printed Florals & Day Dresses',
    metaDescription: 'Authentic vintage R&K Originals dresses — the American label of printed day dresses and florals, found across several decades of 20th-century fashion. Hand-picked and inspected, UK shipping.',
    origin: 'USA — 20th-century American dress label',
    intro: 'R&K Originals was an American dress label whose printed day dresses and florals turn up across several decades of 20th-century fashion, sold at accessible prices. Surviving pieces are collected for their period prints and easy, wearable silhouettes.',
    history: [
      'Much of what we can say about R&K Originals comes from the garments themselves rather than detailed company records. The number and range of surviving pieces point to an American label that produced printed dresses in some volume across several decades.',
      'In look and price point it falls into the same accessible, printed-dress category as Carole Little and Caroline Wells — though that grouping is a useful way to place the label for readers rather than a documented connection between the companies.',
      'Genuine vintage R&K Originals is collected for its period prints and easy silhouettes. As with similar labels, the best way to place a piece is to read the woven label alongside the fabric and construction — there is no real counterfeit market, so this is about recognition rather than authentication.',
    ],
    identificationHeading: 'How to recognise vintage R&K Originals',
    identification: [
      'Look for the original "R&K Originals" label on the garment.',
      'Printed fabrics are common, including florals and other repeating patterns.',
      'Dresses appear frequently among surviving examples, including day dresses and longer-length styles.',
      'Fabrics vary by era and garment type, but rayon, rayon blends, polyester blends, and other lightweight dress fabrics are commonly encountered.',
      'Consider the label, fibre content, garment construction, and overall styling together when identifying a piece.',
    ],
    productMatchers: ['r&k originals'],
    relatedPosts: [RAYON_POST],
  },
  {
    slug: 'mondi',
    name: 'Mondi',
    metaTitle: 'Vintage Mondi — German Print & Colour Womenswear',
    metaDescription: 'Authentic vintage Mondi — the German womenswear label whose surviving pieces often feature bold colour and pattern across dresses, separates and jackets. Hand-picked and inspected, UK shipping.',
    origin: 'Munich, Germany — founded 1967',
    intro: 'Mondi is a recognised German womenswear label of the later twentieth century. Its surviving pieces — dresses, separates, jackets, and coordinated outfits — are often recognisable for their strong use of colour and pattern, though styles varied considerably across the brand\'s lifespan.',
    history: [
      'Mondi was founded in Munich in 1967 by Herwig Zahm and Otto Brüstle, beginning as a knitwear business before expanding into womenswear.',
      'Mondi was part of the late twentieth-century European ready-to-wear tradition, producing dresses, separates, jackets, and coordinated outfits that became widely distributed across parts of Europe.',
      'Most surviving Mondi garments date from the 1970s, 1980s, and 1990s. Bold colour and pattern are common across them, but the brand\'s output varied widely, so styling alone is a weaker guide than the label and country-of-origin markings.',
    ],
    identificationHeading: 'How to recognise vintage Mondi',
    identification: [
      'Look for original Mondi labels on the garment.',
      'Labels marked "Made in West Germany" indicate production before German reunification in 1990; later pieces are marked "Made in Germany".',
      'Many surviving examples feature bold colours, florals, abstract prints, or paisley patterns.',
      'Dresses, skirts, blouses, jackets, and coordinated separates are commonly encountered.',
      'Consider the label, country-of-origin information, fabric composition, and garment styling together when identifying pieces.',
    ],
    productMatchers: ['mondi'],
  },
];

export function findDesignerBySlug(slug: string): DesignerProfile | undefined {
  return DESIGNERS.find((d) => d.slug === slug);
}

export function matchProductsToDesigner(
  products: readonly Product[],
  designer: DesignerProfile,
): Product[] {
  return products.filter((p) => {
    const name = p.name.toLowerCase();
    return designer.productMatchers.some((m) => name.includes(m.toLowerCase()));
  });
}

/** The designer (if any) whose matchers appear in a product's name. */
export function findDesignerForProduct(productName: string): DesignerProfile | undefined {
  const name = productName.toLowerCase();
  return DESIGNERS.find((d) => d.productMatchers.some((m) => name.includes(m.toLowerCase())));
}

/** Designers that cross-link to a given Journal post — the reverse of relatedPosts. */
export function findDesignersForPost(postSlug: string): DesignerProfile[] {
  return DESIGNERS.filter((d) => d.relatedPosts?.some((p) => p.slug === postSlug));
}
