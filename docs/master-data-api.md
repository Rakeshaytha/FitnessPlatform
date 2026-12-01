# RepPath master data API

## Available in RepPath

The API accepts JSON and uses the existing bearer token. Read access follows the route's authorization policy. Administrative writes require an Admin token. The development OpenAPI document is available at `/openapi/v1.json`.

| Master | Read | Write |
| --- | --- | --- |
| Dropdown options | `GET /api/v1/master-options` for active options, `GET /api/v1/master-options/all` for Admin | `PUT /api/v1/master-options/{category}/{code}` for Admin |
| Exercise catalog | `GET /api/exercise-library` for approved, active exercises. `GET /api/exercises` for Admin | `POST /api/exercises` and `PUT /api/exercises/{id}` for Admin, followed by the existing review workflow |
| Diet templates | `GET /api/admin/planning-catalog/meals` for Admin | `PUT /api/admin/planning-catalog/meals` for Admin |
| Nutrition ingredients | `GET /api/v1/admin/nutrition/ingredients` (optional search and page) | `PUT /api/v1/admin/nutrition/ingredients/{code}` |
| Meal ingredients | `GET /api/v1/admin/nutrition/meals/{mealId}/ingredients` | `PUT /api/v1/admin/nutrition/meals/{mealId}/ingredients` |
| Fitness goals | `GET /api/fitness-goals?activeOnly=true` | Existing fitness-goal administration routes |

### Dropdown options

Supported categories are `diet-type`, `cuisine`, `training-location`, and `experience-level`. The read response is an array of records with `category`, `code`, `value`, `sortOrder`, and `isActive`.

Example request to `PUT /api/v1/master-options/cuisine/lebanese`:

```json
{"value":"Lebanese","sortOrder":25,"isActive":true}
```

Success returns `204`. Invalid input returns `400`. A duplicate value or an attempt to rename an existing code's value returns `409`. Retire an option with `isActive: false`. Existing records retain their saved values.

The exercise library and template matching use the exercise catalog for muscle group and exercise type. Numeric dropdowns such as days per week remain constrained by the workout rules. Workouts continue to use the existing goal catalog.

Nutrition writes and reads require an Admin token. Ingredient values are recorded per 100 g. A meal links ingredients by ID and quantity in grams. The API returns totals for the full set of quantities, with null for any nutrient whose value is missing from one or more ingredients.

## Recipe master

| Audience | Operation |
| --- | --- |
| Member or admin | `GET /api/v1/recipes?cuisine=indian&diet=vegetarian&page=1` lists published recipes |
| Admin | `GET /api/v1/admin/recipes?cuisine=indian&page=1` includes drafts |
| Admin | `POST /api/v1/admin/recipes/imports/wikibooks/indian` imports references for review |
| Admin | `POST /api/v1/admin/recipes/imports` accepts reference records from an external source |
| Admin | `PUT /api/v1/admin/recipes/{id}/review` saves the diet classification and publication decision |

The JSON import accepts a source code and an items array containing externalId, name, cuisineCode, and sourceUrl.
The source and external ID identify each recipe. Repeated imports preserve admin decisions and report existing entries.
Wikibooks imports store recipe titles and source links. Ingredient and allergen details remain at the source.
The application reads published records from the database even when a provider is unavailable.
The application-layer IMasterDataSource contract can be used by other masters with their own validation and publication rules.

## Nutrition and Trainer imports

- `GET /api/v1/nutrition/ingredients` and `GET /api/v1/trainers` expose active and available records to authenticated members and admins.
- `POST /api/v1/admin/nutrition/ingredients/imports` and `POST /api/v1/admin/trainers/imports` accept a JSON batch with `source` and `items`. Each item contains `externalId` and `value`. Sample payloads are downloadable in Planning catalog.
- New imports start inactive or unavailable. Repeat imports preserve reviews. Admins can edit and activate records using the existing master screens. Choose a unique source code for each external system.

## External synchronization contract proposal

These routes are proposed and require implementation. Use dedicated integration credentials with separate catalog read and write permissions. A partner should receive access only to the masters it uses. Member details, workout history, health notes, and favourites are excluded from the integration payloads.

| Resource | Export | Import |
| --- | --- | --- |
| Exercise master | `GET /api/v1/integrations/exercises` | `PUT /api/v1/integrations/exercises/{externalId}` |
| Diet master | `GET /api/v1/integrations/diets` | `PUT /api/v1/integrations/diets/{externalId}` |
| Nutrition master | `GET /api/v1/integrations/nutrition-items` | `PUT /api/v1/integrations/nutrition-items/{externalId}` |

- **Exercises** carry a name, exercise type, body part, movement pattern, equipment, difficulty, training location, training defaults, instructions, and media URLs.
- **Diets** carry a name, diet type code, cuisine code, and a meal schedule. A meal can reference nutrition ingredients with quantities in grams.
- **Nutrition items** are food or ingredient records with a name, energy in kcal, protein, carbohydrates, and fat in grams per 100 g, and explicit allergen information. Unknown values remain null. A nutrition item represents ingredient data used by diet templates.

The integration identity determines the source system. The pair of source system and external ID identifies the import so retries update the same record. Draft and review rules apply before imported records enter member-facing exports. Export responses use cursor pagination and stable IDs. Use `400` for malformed data, `409` for conflicts, `422` for invalid references, and `429` with `Retry-After` for rate limits.

## Standalone nutrition catalogs

Authenticated member and admin tokens can read published diet templates through `GET /api/v1/diet-templates` (optional cuisine, diet and page) and available, verified specialists through `GET /api/v1/nutrition-professionals` (optional search). These are catalog reads. Personalized meal searches, including allergy-review handling, use the member Nutrition API.

Admins maintain diet templates through `PUT /api/admin/planning-catalog/meals` and specialist profiles through `GET/PUT /api/v1/admin/nutrition-planning/professionals`. Credential references and private requests are excluded from public catalog responses. The APIs use the application layer and database stores. Partner-specific credentials and provider integrations are separate from these catalog endpoints.
