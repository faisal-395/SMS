using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolMS.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218091147_AddStudents : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "next_admission_no",
            table: "schools");

        migrationBuilder.CreateTable(
            name: "families",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_families", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "number_sequences",
            columns: table => new
            {
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                key = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                next_value = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_number_sequences", x => new { x.school_id, x.key });
            });

        migrationBuilder.CreateTable(
            name: "guardians",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                family_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                relation = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                cnic = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                mobile = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                whats_app = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                occupation = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_guardians", x => x.id);
                table.ForeignKey(
                    name: "fk_guardians_families_family_id",
                    column: x => x.family_id,
                    principalTable: "families",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "students",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                admission_no = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                admission_date = table.Column<DateOnly>(type: "date", nullable: false),
                full_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                father_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                gender = table.Column<int>(type: "integer", nullable: false),
                date_of_birth = table.Column<DateOnly>(type: "date", nullable: true),
                b_form_no = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                religion = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                photo_path = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                previous_school = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                blood_group = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: true),
                status = table.Column<int>(type: "integer", nullable: false),
                family_id = table.Column<Guid>(type: "uuid", nullable: false),
                guardian_id = table.Column<Guid>(type: "uuid", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_students", x => x.id);
                table.ForeignKey(
                    name: "fk_students_families_family_id",
                    column: x => x.family_id,
                    principalTable: "families",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_students_guardians_guardian_id",
                    column: x => x.guardian_id,
                    principalTable: "guardians",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "enrollments",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                student_id = table.Column<Guid>(type: "uuid", nullable: false),
                session_id = table.Column<Guid>(type: "uuid", nullable: false),
                section_id = table.Column<Guid>(type: "uuid", nullable: false),
                roll_no = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_enrollments", x => x.id);
                table.ForeignKey(
                    name: "fk_enrollments_academic_sessions_session_id",
                    column: x => x.session_id,
                    principalTable: "academic_sessions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_enrollments_sections_section_id",
                    column: x => x.section_id,
                    principalTable: "sections",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_enrollments_students_student_id",
                    column: x => x.student_id,
                    principalTable: "students",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "student_documents",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                student_id = table.Column<Guid>(type: "uuid", nullable: false),
                title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                stored_path = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                size_bytes = table.Column<long>(type: "bigint", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_student_documents", x => x.id);
                table.ForeignKey(
                    name: "fk_student_documents_students_student_id",
                    column: x => x.student_id,
                    principalTable: "students",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "withdrawals",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                student_id = table.Column<Guid>(type: "uuid", nullable: false),
                withdrawal_date = table.Column<DateOnly>(type: "date", nullable: false),
                reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                remarks = table.Column<string>(type: "text", nullable: true),
                conduct = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                slc_no = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                last_class = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                outstanding_dues = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_withdrawals", x => x.id);
                table.ForeignKey(
                    name: "fk_withdrawals_students_student_id",
                    column: x => x.student_id,
                    principalTable: "students",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_enrollments_school_id",
            table: "enrollments",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_enrollments_section_id",
            table: "enrollments",
            column: "section_id");

        migrationBuilder.CreateIndex(
            name: "ix_enrollments_session_id_section_id",
            table: "enrollments",
            columns: new[] { "session_id", "section_id" });

        migrationBuilder.CreateIndex(
            name: "ix_enrollments_student_id_session_id",
            table: "enrollments",
            columns: new[] { "student_id", "session_id" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_families_school_id",
            table: "families",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_families_school_id_code",
            table: "families",
            columns: new[] { "school_id", "code" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_guardians_cnic",
            table: "guardians",
            column: "cnic");

        migrationBuilder.CreateIndex(
            name: "ix_guardians_family_id",
            table: "guardians",
            column: "family_id");

        migrationBuilder.CreateIndex(
            name: "ix_guardians_mobile",
            table: "guardians",
            column: "mobile");

        migrationBuilder.CreateIndex(
            name: "ix_guardians_school_id",
            table: "guardians",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_student_documents_school_id",
            table: "student_documents",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_student_documents_student_id",
            table: "student_documents",
            column: "student_id");

        migrationBuilder.CreateIndex(
            name: "ix_students_family_id",
            table: "students",
            column: "family_id");

        migrationBuilder.CreateIndex(
            name: "ix_students_full_name",
            table: "students",
            column: "full_name");

        migrationBuilder.CreateIndex(
            name: "ix_students_guardian_id",
            table: "students",
            column: "guardian_id");

        migrationBuilder.CreateIndex(
            name: "ix_students_school_id",
            table: "students",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_students_school_id_admission_no",
            table: "students",
            columns: new[] { "school_id", "admission_no" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_students_status",
            table: "students",
            column: "status");

        migrationBuilder.CreateIndex(
            name: "ix_withdrawals_school_id",
            table: "withdrawals",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_withdrawals_school_id_slc_no",
            table: "withdrawals",
            columns: new[] { "school_id", "slc_no" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_withdrawals_student_id",
            table: "withdrawals",
            column: "student_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "enrollments");

        migrationBuilder.DropTable(
            name: "number_sequences");

        migrationBuilder.DropTable(
            name: "student_documents");

        migrationBuilder.DropTable(
            name: "withdrawals");

        migrationBuilder.DropTable(
            name: "students");

        migrationBuilder.DropTable(
            name: "guardians");

        migrationBuilder.DropTable(
            name: "families");

        migrationBuilder.AddColumn<int>(
            name: "next_admission_no",
            table: "schools",
            type: "integer",
            nullable: false,
            defaultValue: 0);
    }
}
