using Backend.Application.Repositories;
using Backend.Domain.Entities;
using EFCore.BulkExtensions;
using GTranslate.Translators;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using System.Xml;
using System.Xml.Linq;

namespace Backend.Infrastructure.Repositories
{
    public class MySqlDrugInteractionRepository : IDrugInteractionRepository
    {
        private readonly MySqlDbContext _context;

        public MySqlDrugInteractionRepository(MySqlDbContext context)
        {
            _context = context;
        }

        public async Task<string?> GetDrugBankIdByAtcCodeAsync(string atcCode)
        {
            return await _context.AtcDrugMappings
                .Where(m => m.AtcCode == atcCode)
                .Select(m => m.DrugBankId)
                .FirstOrDefaultAsync();
        }

        public async Task<List<string>> GetDrugBankIdsByAtcCodesAsync(List<string> atcCode)
        {
            if (atcCode == null || !atcCode.Any())
            {
                return new List<string>();
            }

            var drugBankIds = new List<string>();
            var connectionString = _context.Database.GetConnectionString()!;

            await using var conn = new MySqlConnection(connectionString);
            await conn.OpenAsync();

            var sb = new System.Text.StringBuilder("SELECT DISTINCT DrugBankId FROM AtcDrugMappings WHERE AtcCode IN (");
            var parameters = new List<MySqlParameter>();

            for (int i = 0; i < atcCode.Count; i++)
            {
                sb.Append(i == 0 ? "" : ",");
                sb.Append($"@p{i}");
                parameters.Add(new MySqlParameter($"@p{i}", atcCode[i]));
            }
            sb.Append(")");

            await using var cmd = new MySqlCommand(sb.ToString(), conn);
            cmd.Parameters.AddRange(parameters.ToArray());

            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                drugBankIds.Add(reader.GetString(0));
            }

            return drugBankIds;
        }

        public async Task<List<DrugInteraction>> GetInteractionsAsync(string newDrugBankId, List<string> existingDrugBankIds)
        {
            if (existingDrugBankIds == null || !existingDrugBankIds.Any())
            {
                return new List<DrugInteraction>();
            }

            var interactions = new List<DrugInteraction>();
            var connectionString = _context.Database.GetConnectionString()!;

            await using var conn = new MySqlConnection(connectionString);
            await conn.OpenAsync();

            var inClauseBuilder = new System.Text.StringBuilder("(");
            var parameters = new List<MySqlParameter>
            {
                new MySqlParameter("@newId", newDrugBankId)
            };

            for (int i = 0; i < existingDrugBankIds.Count; i++)
            {
                inClauseBuilder.Append(i == 0 ? "" : ",");
                inClauseBuilder.Append($"@p{i}");
                parameters.Add(new MySqlParameter($"@p{i}", existingDrugBankIds[i]));
            }
            inClauseBuilder.Append(")");

            var inClause = inClauseBuilder.ToString();

            var sql = $@"
                SELECT Id, SourceDrugBankId, TargetDrugBankId, TargetName, Description 
                FROM DrugInteractions 
                WHERE (SourceDrugBankId = @newId AND TargetDrugBankId IN {inClause}) 
                   OR (SourceDrugBankId IN {inClause} AND TargetDrugBankId = @newId)";

            await using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddRange(parameters.ToArray());

            await using var reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                interactions.Add(new DrugInteraction
                {
                    Id = reader.GetInt32(reader.GetOrdinal("Id")),
                    SourceDrugBankId = reader.GetString(reader.GetOrdinal("SourceDrugBankId")),
                    TargetDrugBankId = reader.GetString(reader.GetOrdinal("TargetDrugBankId")),

                    TargetName = reader.IsDBNull(reader.GetOrdinal("TargetName"))
                                 ? string.Empty
                                 : reader.GetString(reader.GetOrdinal("TargetName")),

                    Description = reader.IsDBNull(reader.GetOrdinal("Description"))
                                  ? string.Empty
                                  : reader.GetString(reader.GetOrdinal("Description"))
                });
            }

            return interactions;
        }

        // Die Live-Tabellen werden erst ganz am Ende ersetzt: Der Import schreibt in Staging-Tabellen
        // und tauscht sie per RENAME TABLE atomar aus. Bricht der Import ab, bleiben die alten Daten erhalten.
        // (Eine EF-Transaktion half hier nicht: Geschrieben wird über eigene MySqlConnections,
        // und TRUNCATE committet in MySQL implizit.)
        private static readonly string[] DrugTables = { "AtcDrugMappings", "DrugInteractions", "DrugDetails" };
        private const string StagingSuffix = "_Staging";
        private const string OldSuffix = "_Old";

        public async Task RebuildFromXmlAsync(string xmlPath)
        {
            var connectionString = _context.Database.GetConnectionString()!;

            await using var conn = new MySqlConnection(connectionString);
            await conn.OpenAsync();

            await PrepareStagingTablesAsync(conn);

            try
            {
                await ImportIntoStagingAsync(conn, xmlPath);
                await EnsureStagingIsUsableAsync(conn);
                await SwapStagingIntoLiveAsync(conn);
            }
            catch
            {
                await DropTablesAsync(conn, StagingSuffix);
                throw;
            }

            _context.ChangeTracker.Clear();
        }

        private static async Task PrepareStagingTablesAsync(MySqlConnection conn)
        {
            // Reste eines früher abgebrochenen Imports entfernen
            await DropTablesAsync(conn, StagingSuffix);
            await DropTablesAsync(conn, OldSuffix);

            foreach (var table in DrugTables)
            {
                await ExecuteAsync(conn, $"CREATE TABLE `{table}{StagingSuffix}` LIKE `{table}`");
            }
        }

        private static async Task ImportIntoStagingAsync(MySqlConnection conn, string xmlPath)
        {
            var processedInteractions = new HashSet<string>();
            var mappingsBatch = new List<AtcDrugMapping>();
            var interactionsBatch = new List<DrugInteraction>();
            var detailsBatch = new List<DrugDetail>();

            const int batchSize = 15000;
            const int detailsBatchSize = 250;

            using var reader = XmlReader.Create(xmlPath);
            reader.MoveToContent();

            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element || reader.Name != "drug")
                {
                    continue;
                }

                using var drugReader = reader.ReadSubtree();
                var drugXml = XElement.Load(drugReader);
                var ns = drugXml.Name.Namespace;

                var primaryId = drugXml
                    .Elements(ns + "drugbank-id")
                    .FirstOrDefault(e => (string?)e.Attribute("primary") == "true")?.Value;

                var drugName = drugXml.Element(ns + "name")?.Value;

                if (string.IsNullOrEmpty(primaryId)) continue;

                var toxicity = drugXml.Element(ns + "toxicity")?.Value;
                var pharmacodynamics = drugXml.Element(ns + "pharmacodynamics")?.Value;
                var snpReactions = drugXml.Element(ns + "snp-adverse-drug-reactions")?.Value;

                if (!string.IsNullOrWhiteSpace(toxicity) ||
                    !string.IsNullOrWhiteSpace(pharmacodynamics) ||
                    !string.IsNullOrWhiteSpace(snpReactions))
                {
                    detailsBatch.Add(new DrugDetail
                    {
                        DrugBankId = primaryId,
                        Toxicity = toxicity?.Trim(),
                        Pharmacodynamics = pharmacodynamics?.Trim(),
                        SnpAdverseReactions = snpReactions?.Trim()
                    });
                }

                foreach (var atc in drugXml.Descendants(ns + "atc-code"))
                {
                    var code = atc.Attribute("code")?.Value;
                    if (!string.IsNullOrEmpty(code))
                    {
                        mappingsBatch.Add(new AtcDrugMapping
                        {
                            AtcCode = code,
                            DrugBankId = primaryId,
                            DrugName = drugName ?? "Unbekannt"
                        });
                    }
                }

                foreach (var inter in drugXml.Descendants(ns + "drug-interaction"))
                {
                    var targetId = inter.Element(ns + "drugbank-id")?.Value;
                    if (!string.IsNullOrEmpty(targetId))
                    {
                        var key = string.Compare(primaryId, targetId) < 0
                            ? $"{primaryId}_{targetId}"
                            : $"{targetId}_{primaryId}";

                        if (processedInteractions.Add(key))
                        {
                            interactionsBatch.Add(new DrugInteraction
                            {
                                SourceDrugBankId = primaryId,
                                TargetDrugBankId = targetId,
                                TargetName = inter.Element(ns + "name")?.Value ?? "Unbekannt",
                                Description = inter.Element(ns + "description")?.Value ?? ""
                            });
                        }
                    }
                }

                if (mappingsBatch.Count >= batchSize)
                    await FlushMappingsAsync(conn, mappingsBatch);

                if (interactionsBatch.Count >= batchSize)
                    await FlushInteractionsAsync(conn, interactionsBatch);

                if (detailsBatch.Count >= detailsBatchSize)
                    await FlushDetailsAsync(conn, detailsBatch);
            }

            await FlushMappingsAsync(conn, mappingsBatch);
            await FlushInteractionsAsync(conn, interactionsBatch);
            await FlushDetailsAsync(conn, detailsBatch);
        }

        // Eine leere oder unvollständige XML-Datei darf die vorhandenen Daten nicht ersetzen
        private static async Task EnsureStagingIsUsableAsync(MySqlConnection conn)
        {
            await using var cmd = new MySqlCommand($"SELECT COUNT(*) FROM `AtcDrugMappings{StagingSuffix}`", conn);
            var mappingCount = Convert.ToInt64(await cmd.ExecuteScalarAsync());

            if (mappingCount == 0)
            {
                throw new InvalidOperationException("Der Import hat keine ATC-Zuordnungen geliefert. Die vorhandenen Wirkstoffdaten bleiben unverändert.");
            }
        }

        private static async Task SwapStagingIntoLiveAsync(MySqlConnection conn)
        {
            // RENAME TABLE mit mehreren Paaren ist in MySQL atomar: Leser sehen entweder
            // nur die alten oder nur die neuen Tabellen, nie leere
            var renames = DrugTables.SelectMany(table => new[]
            {
                $"`{table}` TO `{table}{OldSuffix}`",
                $"`{table}{StagingSuffix}` TO `{table}`"
            });

            await ExecuteAsync(conn, $"RENAME TABLE {string.Join(", ", renames)}");
            await DropTablesAsync(conn, OldSuffix);
        }

        private static async Task DropTablesAsync(MySqlConnection conn, string suffix)
        {
            var tables = string.Join(", ", DrugTables.Select(table => $"`{table}{suffix}`"));
            await ExecuteAsync(conn, $"DROP TABLE IF EXISTS {tables}");
        }

        private static async Task ExecuteAsync(MySqlConnection conn, string sql)
        {
            await using var cmd = new MySqlCommand(sql, conn);
            await cmd.ExecuteNonQueryAsync();
        }

        private static async Task FlushMappingsAsync(MySqlConnection conn, List<AtcDrugMapping> mappings)
        {
            if (!mappings.Any()) return;

            const int chunkSize = 1000;
            for (int i = 0; i < mappings.Count; i += chunkSize)
            {
                var chunk = mappings.Skip(i).Take(chunkSize).ToList();

                var sb = new System.Text.StringBuilder($"INSERT INTO `AtcDrugMappings{StagingSuffix}` (AtcCode, DrugBankId, DrugName) VALUES ");
                var parameters = new List<MySqlParameter>();

                for (int j = 0; j < chunk.Count; j++)
                {
                    sb.Append(j == 0 ? "" : ",");
                    sb.Append($"(@ac{j},@di{j},@dn{j})");
                    parameters.Add(new MySqlParameter($"@ac{j}", chunk[j].AtcCode));
                    parameters.Add(new MySqlParameter($"@di{j}", chunk[j].DrugBankId));
                    parameters.Add(new MySqlParameter($"@dn{j}", chunk[j].DrugName));
                }

                await using var cmd = new MySqlCommand(sb.ToString(), conn);
                cmd.Parameters.AddRange(parameters.ToArray());
                await cmd.ExecuteNonQueryAsync();
            }

            mappings.Clear();
        }

        private static async Task FlushInteractionsAsync(MySqlConnection conn, List<DrugInteraction> interactions)
        {
            if (!interactions.Any()) return;

            const int chunkSize = 1000;
            for (int i = 0; i < interactions.Count; i += chunkSize)
            {
                var chunk = interactions.Skip(i).Take(chunkSize).ToList();

                var sb = new System.Text.StringBuilder($"INSERT INTO `DrugInteractions{StagingSuffix}` (SourceDrugBankId, TargetDrugBankId, TargetName, Description) VALUES ");
                var parameters = new List<MySqlParameter>();

                for (int j = 0; j < chunk.Count; j++)
                {
                    sb.Append(j == 0 ? "" : ",");
                    sb.Append($"(@s{j},@t{j},@tn{j},@d{j})");
                    parameters.Add(new MySqlParameter($"@s{j}", chunk[j].SourceDrugBankId));
                    parameters.Add(new MySqlParameter($"@t{j}", chunk[j].TargetDrugBankId));
                    parameters.Add(new MySqlParameter($"@tn{j}", chunk[j].TargetName));
                    parameters.Add(new MySqlParameter($"@d{j}", chunk[j].Description));
                }

                await using var cmd = new MySqlCommand(sb.ToString(), conn);
                cmd.Parameters.AddRange(parameters.ToArray());
                await cmd.ExecuteNonQueryAsync();
            }

            interactions.Clear();
        }

        private static async Task FlushDetailsAsync(MySqlConnection conn, List<DrugDetail> details)
        {
            if (!details.Any()) return;

            const int chunkSize = 250;
            for (int i = 0; i < details.Count; i += chunkSize)
            {
                var chunk = details.Skip(i).Take(chunkSize).ToList();

                var sb = new System.Text.StringBuilder($"INSERT INTO `DrugDetails{StagingSuffix}` (DrugBankId, Toxicity, Pharmacodynamics, SnpAdverseReactions) VALUES ");
                var parameters = new List<MySqlParameter>();

                for (int j = 0; j < chunk.Count; j++)
                {
                    sb.Append(j == 0 ? "" : ",");
                    sb.Append($"(@di{j},@tx{j},@pd{j},@sn{j})");

                    parameters.Add(new MySqlParameter($"@di{j}", chunk[j].DrugBankId));
                    parameters.Add(new MySqlParameter($"@tx{j}", chunk[j].Toxicity ?? (object)DBNull.Value));
                    parameters.Add(new MySqlParameter($"@pd{j}", chunk[j].Pharmacodynamics ?? (object)DBNull.Value));
                    parameters.Add(new MySqlParameter($"@sn{j}", chunk[j].SnpAdverseReactions ?? (object)DBNull.Value));
                }

                await using var cmd = new MySqlCommand(sb.ToString(), conn);
                cmd.Parameters.AddRange(parameters.ToArray());
                await cmd.ExecuteNonQueryAsync();
            }

            details.Clear();
        }

        public async Task<List<DrugInteraction>> GetInteractionsAmongAsync(List<string> drugBankIds)
        {
            if (drugBankIds == null || drugBankIds.Count < 2) return new List<DrugInteraction>();

            var interactions = new List<DrugInteraction>();
            var connectionString = _context.Database.GetConnectionString()!;
            await using var conn = new MySqlConnection(connectionString);
            await conn.OpenAsync();

            var inClauseBuilder = new System.Text.StringBuilder("(");
            var parameters = new List<MySqlParameter>();
            for (int i = 0; i < drugBankIds.Count; i++)
            {
                inClauseBuilder.Append(i == 0 ? "" : ",");
                inClauseBuilder.Append($"@p{i}");
                parameters.Add(new MySqlParameter($"@p{i}", drugBankIds[i]));
            }
            inClauseBuilder.Append(")");
            var inClause = inClauseBuilder.ToString();

            var sql = $@"
                SELECT Id, SourceDrugBankId, TargetDrugBankId, TargetName, Description 
                FROM DrugInteractions 
                WHERE SourceDrugBankId IN {inClause} AND TargetDrugBankId IN {inClause}";

            await using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddRange(parameters.ToArray());

            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                interactions.Add(new DrugInteraction
                {
                    Id = reader.GetInt32(reader.GetOrdinal("Id")),
                    SourceDrugBankId = reader.GetString(reader.GetOrdinal("SourceDrugBankId")),
                    TargetDrugBankId = reader.GetString(reader.GetOrdinal("TargetDrugBankId")),
                    TargetName = reader.IsDBNull(reader.GetOrdinal("TargetName")) ? "" : reader.GetString(reader.GetOrdinal("TargetName")),
                    Description = reader.IsDBNull(reader.GetOrdinal("Description")) ? "" : reader.GetString(reader.GetOrdinal("Description"))
                });
            }

            return interactions;
        }

        public async Task<List<DrugDetail>> GetDrugDetailsAsync(List<string> drugBankIds)
        {
            if (drugBankIds == null || !drugBankIds.Any()) return new List<DrugDetail>();

            var details = new List<DrugDetail>();
            var connectionString = _context.Database.GetConnectionString()!;
            await using var conn = new MySqlConnection(connectionString);
            await conn.OpenAsync();

            var inClauseBuilder = new System.Text.StringBuilder("(");
            var parameters = new List<MySqlParameter>();
            for (int i = 0; i < drugBankIds.Count; i++)
            {
                inClauseBuilder.Append(i == 0 ? "" : ",");
                inClauseBuilder.Append($"@p{i}");
                parameters.Add(new MySqlParameter($"@p{i}", drugBankIds[i]));
            }
            inClauseBuilder.Append(")");
            var inClause = inClauseBuilder.ToString();

            var sql = $"SELECT Id, DrugBankId, Toxicity, Pharmacodynamics, SnpAdverseReactions FROM DrugDetails WHERE DrugBankId IN {inClause}";

            await using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddRange(parameters.ToArray());

            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                details.Add(new DrugDetail
                {
                    Id = reader.GetInt32(reader.GetOrdinal("Id")),
                    DrugBankId = reader.GetString(reader.GetOrdinal("DrugBankId")),
                    Toxicity = reader.IsDBNull(reader.GetOrdinal("Toxicity")) ? null : reader.GetString(reader.GetOrdinal("Toxicity")),
                    Pharmacodynamics = reader.IsDBNull(reader.GetOrdinal("Pharmacodynamics")) ? null : reader.GetString(reader.GetOrdinal("Pharmacodynamics")),
                    SnpAdverseReactions = reader.IsDBNull(reader.GetOrdinal("SnpAdverseReactions")) ? null : reader.GetString(reader.GetOrdinal("SnpAdverseReactions"))
                });
            }

            return details;
        }
    }
}