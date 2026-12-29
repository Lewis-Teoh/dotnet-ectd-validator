using System.IO.Compression;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ZipValidatorClassLib.Tests
{
    /// <summary>
    /// The read-only file attribute must neither fail validation nor be altered by it.
    /// </summary>
    public sealed class ReadOnlyAttributeUnitTest : IDisposable
    {
        private const string SourcePackage = "./EctdPackageTestFile/e20230801sg1234_0001.zip";
        private const string CoverLetterFolder = "e20230801sg1234/0001/m1/sg/1-0-correspondence/1-0-1-cover-letter/";
        private const string ExcelEntryName = CoverLetterFolder + "data.xlsx";

        private readonly string _packagePath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.zip");

        public void Dispose() => File.Delete(_packagePath);

        [Theory]
        [InlineData(FileAttributes.Archive, false)]
        [InlineData(FileAttributes.Archive, true)]
        [InlineData(FileAttributes.Archive | FileAttributes.ReadOnly, false)]
        [InlineData(FileAttributes.Archive | FileAttributes.ReadOnly, true)]
        public async Task ExcelFile_WithOrWithoutReadOnly_PassesAndPackageIsUnchanged(FileAttributes attributes, bool parallelExtract)
        {
            CreatePackage(attributes);
            await AssertValidationResult(attributes, parallelExtract);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task AllFilesReadOnly_PassesAndPackageIsUnchanged(bool parallelExtract)
        {
            const FileAttributes attributes = FileAttributes.Archive | FileAttributes.ReadOnly;
            CreatePackage(attributes, allFilesReadOnly: true);
            await AssertValidationResult(attributes, parallelExtract);
        }

        [Theory]
        [InlineData(FileAttributes.Hidden)]
        [InlineData(FileAttributes.Hidden | FileAttributes.ReadOnly)]
        public async Task HiddenExcelFile_IsRejectedRegardlessOfReadOnly(FileAttributes attributes)
        {
            CreatePackage(attributes);
            await AssertValidationResult(attributes, parallelExtract: false, ZipValidatorErrorTypes.ContainsHiddenFiles);
        }

        private async Task AssertValidationResult(FileAttributes attributes, bool parallelExtract, params ZipValidatorErrorTypes[] expectedErrors)
        {
            // Guards against the test package silently losing the attribute under test.
            Assert.Equal(attributes, ReadExcelAttributes());
            byte[] before = File.ReadAllBytes(_packagePath);

            var options = new ValidatorOptions { CheckPasswordEncryptedPdf = true, ParallelExtract = parallelExtract };
            var runner = new ValidatorRunner(_packagePath, NullLogger<ValidatorRunner>.Instance, options);
            List<ZipValidatorErrorTypes> errors = await runner.Validate();

            Assert.Equal(expectedErrors, errors);
            Assert.True(before.AsSpan().SequenceEqual(File.ReadAllBytes(_packagePath)), "Validation modified the package.");
        }

        private FileAttributes ReadExcelAttributes()
        {
            using var zip = Ionic.Zip.ZipFile.Read(_packagePath);
            return zip[ExcelEntryName].Attributes;
        }

        /// <summary>
        /// Copies a valid package and adds an Excel file next to the cover letter.
        /// Entries stay in folder order because the structure validation depends on it.
        /// </summary>
        private void CreatePackage(FileAttributes excelAttributes, bool allFilesReadOnly = false)
        {
            using ZipArchive source = ZipFile.OpenRead(SourcePackage);
            using ZipArchive target = ZipFile.Open(_packagePath, ZipArchiveMode.Create);

            foreach (ZipArchiveEntry entry in source.Entries)
            {
                ZipArchiveEntry copy = target.CreateEntry(entry.FullName);
                copy.ExternalAttributes = entry.ExternalAttributes;
                if (entry.FullName.EndsWith('/'))
                    continue;

                if (allFilesReadOnly)
                    copy.ExternalAttributes |= (int)FileAttributes.ReadOnly;

                using (Stream from = entry.Open())
                using (Stream to = copy.Open())
                    from.CopyTo(to);

                if (entry.FullName == CoverLetterFolder + "1-0-1-cover-letter.pdf")
                {
                    // The validator never opens Excel files, so placeholder content is enough.
                    ZipArchiveEntry excel = target.CreateEntry(ExcelEntryName);
                    excel.ExternalAttributes = (int)excelAttributes;
                    using var writer = new StreamWriter(excel.Open());
                    writer.Write("placeholder");
                }
            }
        }
    }
}
