namespace ChoukStudio.Data

open System.Threading
open Dapper

/// Row shape returned by Dapper (snake_case columns mapped by alias).
[<CLIMutable>]
type CategoryRow =
    { Id: int64
      Code: string
      SlugFr: string
      SlugEn: string
      NameFr: string
      NameEn: string
      SortOrder: int64 }

/// First repository of the skeleton; the other ones (stories, images, requests,
/// testimonials, prices, admin users) follow the same pattern.
module Categories =
    let listAll (db: ConnectionFactory) (ct: CancellationToken) =
        task {
            use! connection = db.OpenAsync ct

            let sql =
                """
                SELECT id, code, slug_fr AS SlugFr, slug_en AS SlugEn,
                       name_fr AS NameFr, name_en AS NameEn, sort_order AS SortOrder
                FROM session_category
                ORDER BY sort_order
                """

            let! rows = connection.QueryAsync<CategoryRow>(CommandDefinition(sql, cancellationToken = ct))
            return List.ofSeq rows
        }
